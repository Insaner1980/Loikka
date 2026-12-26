using Microsoft.Windows.Storage.Pickers;
using Loikka.Core.Models;

namespace Loikka_App.Services;

public sealed class NativeFiles
{
    private const string PhotosFolder = "photos";
    private readonly AppSession session;
    public NativeFiles(AppSession session) => this.session = session;
    private static readonly string[] ImageExtensions = [".jpg", ".jpeg", ".png", ".gif", ".webp"];
    public Task<string?> PickImage() => Pick(ImageExtensions);
    public async Task<string?> Pick(params string[] extensions)
    {
        var picker = new FileOpenPicker(session.Window.AppWindow.Id)
        {
            CommitButtonText = "Valitse"
        };
        foreach (string extension in extensions)
        {
            picker.FileTypeFilter.Add(extension);
        }

        return (await picker.PickSingleFileAsync())?.Path;
    }

    public async Task<string?> SaveJson(string suggestedName)
    {
        var picker = new FileSavePicker(session.Window.AppWindow.Id)
        {
            SuggestedFileName = suggestedName
        };
        picker.FileTypeChoices.Add("JSON", new List<string> { ".json" });
        return (await picker.PickSaveFileAsync())?.Path;
    }

    public async Task<string?> Folder() => (await new FolderPicker(session.Window.AppWindow.Id).PickSingleFolderAsync())?.Path;
    public string Resolve(string path)
    {
        if (Path.IsPathFullyQualified(path))
        {
            return path;
        }

        var full = Path.GetFullPath(Path.Combine(session.Database.RootPath, path));
        if (!full.StartsWith(session.Database.RootPath.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Kuvan polku ei kuulu tietohakemistoon.");
        }

        return full;
    }

    public Uri? ImageUri(string? path) => string.IsNullOrWhiteSpace(path) ? null : new Uri(Resolve(path));
    public Task<Photo> AddPhoto(string source, string entity, long id, string? eventName) => session.TrackStorage(async () =>
    {
        var photo = await StagePhoto(source, entity, id, eventName);
        try
        {
            return await session.Run(db => db.SavePhotoAsync(photo));
        }
        catch
        {
            DiscardStaged(photo);

            throw;
        }
    });

    private async Task<Photo> StagePhoto(string source, string entity, long id, string? eventName)
    {
        if (entity is not ("athletes" or "results" or "competitions") || id <= 0)
        {
            throw new InvalidDataException("Valitse kuvan kohde.");
        }

        return await Task.Run(async () =>
        {
            var key = Guid.NewGuid().ToString("N");
            string relative = Path.Combine(PhotosFolder, entity, id.ToString(), key + ImageExtension(source));
            string thumb = Path.Combine(PhotosFolder, "thumbnails", key + ".png");
            var target = Resolve(relative);
            var thumbnail = Resolve(thumb);
            Directory.CreateDirectory(Path.GetDirectoryName(thumbnail)!);
            var info = await CopyImage(source, target, thumbnail);
            return new Photo
            {
                EntityType = entity,
                EntityId = id,
                FilePath = relative,
                ThumbnailPath = thumb,
                OriginalName = Path.GetFileName(source),
                Width = (int)info.Width,
                Height = (int)info.Height,
                SizeBytes = info.Bytes,
                EventName = eventName
            };
        }, CancellationToken.None);
    }

    private static string ImageExtension(string source)
    {
        var ext = Path.GetExtension(source).ToLowerInvariant();
        return ImageExtensions.Contains(ext) ? ext : throw new InvalidDataException("Kuvatiedoston muotoa ei tueta.");
    }

    private static async Task<(uint Width, uint Height, long Bytes)> CopyImage(string source, string target, string? thumbnail = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(source, target);
        try
        {
            var bytes = new FileInfo(target).Length;
            var info = await NativeImageCodec.DecodeAsync(target, thumbnail);
            return (info.Width, info.Height, bytes);
        }
        catch
        {
            File.Delete(target);
            throw;
        }
    }

    public Task<string> StageProfile(string source, long athleteId) => Task.Run(async () =>
    {
        var relative = Path.Combine("profile_photos", $"athlete_{athleteId}_{Guid.NewGuid():N}{ImageExtension(source)}");
        await CopyImage(source, Resolve(relative));
        return relative;
    }, CancellationToken.None);

    public void DiscardProfile(string relative) => DeleteIn("profile_photos", relative);

    private void DiscardStaged(Photo photo)
    {
        DeleteIn(PhotosFolder, photo.FilePath);
        if (photo.ThumbnailPath is not null) DeleteIn(PhotosFolder, photo.ThumbnailPath);
    }

    public Task DeletePhotos(IReadOnlyList<Photo> selected) => session.HoldDataRoot(() => session.Run(async db =>
    {
        await db.DeletePhotosAsync(selected.Select(p => p.Id));
        var photos = await db.GetPhotosAsync();
        var athletes = await db.GetAthletesAsync();
        var references = photos.SelectMany(p => new[] { p.FilePath, p.ThumbnailPath }).Concat(athletes.Select(a => a.PhotoPath));
        var candidates = selected.SelectMany(p => new[] { p.FilePath, p.ThumbnailPath });
        Loikka.Infrastructure.Photos.ManagedPhotoFiles.DeleteUnreferenced(db.RootPath, candidates, references);
    }));

    private void DeleteIn(string folder, string path)
    {
        var full = Resolve(path);
        var root = Path.GetFullPath(Path.Combine(session.Database.RootPath, folder)) + Path.DirectorySeparatorChar;
        if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase) && File.Exists(full))
        {
            File.Delete(full);
        }
    }
}
