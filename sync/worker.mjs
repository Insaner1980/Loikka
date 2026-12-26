const headers = {'cache-control':'private, no-store', 'x-content-type-options':'nosniff', 'referrer-policy':'no-referrer'}
const reply = (code, body = null, extra = {}) => new Response(body, {status:code, headers:{...headers,...extra}})
const hex = bytes => Array.from(new Uint8Array(bytes), x => x.toString(16).padStart(2,'0')).join('')
const sha = async value => hex(await crypto.subtle.digest('SHA-256', new TextEncoder().encode(value)))
const digest = /^[0-9a-f]{64}$/
const fingerprint = 'F6:ED:10:FC:F1:9C:9A:A5:F6:A3:1A:53:35:8C:C2:45:F4:87:FE:5B:17:65:E7:02:80:80:E0:20:AE:BB:7D:05'

export default {
  async fetch(req, env) {
    const url = new URL(req.url)
    if (url.pathname === '/.well-known/assetlinks.json' && req.method === 'GET') {
      return Response.json([{relation:['delegate_permission/common.handle_all_urls'],
        target:{namespace:'android_app',package_name:'fi.loikka.android.debug',sha256_cert_fingerprints:[fingerprint]}}])
    }
    if (url.pathname === '/pair' && req.method === 'GET') {
      return reply(200,'Avaa linkki Loikassa tai kopioi se Loikan synkronointiasetuksiin.',{'content-type':'text/plain; charset=utf-8'})
    }
    if (url.search || !url.pathname.startsWith('/v1/') || !digest.test(env.OWNER_VERIFIER)) return reply(404)
    if (!/^Bearer [\w-]{43}$/.test(req.headers.get('authorization') || '')) return reply(401)
    const ns = env.JOURNAL.jurisdiction('eu')
    return ns.get(ns.idFromName(env.OWNER_VERIFIER)).fetch(req)
  }
}

export class Journal {
  constructor(ctx, env) {
    this.ctx = ctx
    this.owner = env.OWNER_VERIFIER
    this.sql = ctx.storage.sql
    this.sql.exec('CREATE TABLE IF NOT EXISTS auth (id INTEGER PRIMARY KEY, phone TEXT, ticket TEXT, expires INTEGER, wrapped TEXT)')
    this.sql.exec('INSERT OR IGNORE INTO auth(id) VALUES(1)')
    this.sql.exec('CREATE TABLE IF NOT EXISTS versions (rev INTEGER PRIMARY KEY, data BLOB NOT NULL)')
    this.sql.exec('CREATE TABLE IF NOT EXISTS media (id TEXT PRIMARY KEY, data BLOB NOT NULL)')
  }
  async fetch(req) {
    const path = new URL(req.url).pathname.slice(4)
    const method = req.method
    const token = await sha(req.headers.get('authorization').slice(7))
    const owner = token === this.owner
    const sql = (q,...p) => this.sql.exec(q,...p)
    const auth = () => sql('SELECT * FROM auth WHERE id=1').one()
    if (method === 'POST' && path === 'claim') {
      if (Number(req.headers.get('content-length')) !== 64) return reply(400)
      const phone = await req.text()
      const state = auth()
      if (!digest.test(phone) || token !== state.ticket || Date.now() >= state.expires) return reply(403)
      sql('UPDATE auth SET phone=?,ticket=NULL,expires=NULL,wrapped=NULL WHERE id=1',phone)
      return reply(200,state.wrapped)
    }
    if (!owner && token !== auth().phone) return reply(403)
    if (owner && path === 'phone') {
      if (method === 'DELETE') {
        sql('UPDATE auth SET phone=NULL,ticket=NULL,expires=NULL,wrapped=NULL WHERE id=1')
        return reply(204)
      }
      if (method === 'POST') {
        if (!(Number(req.headers.get('content-length')) <= 256)) return reply(413)
        const [ticket, wrapped] = (await req.text()).split('.')
        if (!digest.test(ticket) || !/^[\w-]{80}$/.test(wrapped || '')) return reply(400)
        sql('UPDATE auth SET ticket=?,expires=?,wrapped=? WHERE id=1',ticket,Date.now()+300000,wrapped)
        return reply(204)
      }
    }
    const media = /^media\/[a-f0-9]{64}\/[0-9]{1,3}$/.test(path)
    if (path !== 'journal' && !media) return reply(404)
    const latest = () => sql('SELECT COALESCE(MAX(rev),0) AS rev FROM versions').one().rev
    if (method === 'GET' || method === 'HEAD') {
      if (media) {
        if (method === 'HEAD') return reply(sql('SELECT 1 FROM media WHERE id=?',path).toArray().length ? 200 : 404)
        const row = sql('SELECT data FROM media WHERE id=?',path).toArray()[0]
        return row ? reply(200,row.data) : reply(404)
      }
      const rev = latest()
      const h = {'x-revision':String(rev)}
      if (!rev || method === 'HEAD' || req.headers.get('x-revision') === String(rev)) return reply(204,null,h)
      return reply(200,sql('SELECT data FROM versions WHERE rev=?',rev).one().data,h)
    }
    if (method !== 'PUT') return reply(405)
    const size = Number(req.headers.get('content-length'))
    if (size < 29 || size > (media ? 524316 : 1800000)) return reply(413)
    const data = await req.arrayBuffer()
    // Re-check the credential and revision after the last yield. No await during commit.
    if (!owner && token !== auth().phone) return reply(403)
    if (media) {
      sql('INSERT OR IGNORE INTO media VALUES(?,?)',path,data)
      return reply(204)
    }
    const rev = latest()
    if (req.headers.get('x-revision') !== String(rev)) return reply(409)
    this.ctx.storage.transactionSync(() => {
      sql('INSERT INTO versions VALUES(?,?)',rev+1,data)
      sql('DELETE FROM versions WHERE rev<=?',rev-19)
    })
    return reply(204,null,{'x-revision':String(rev+1)})
  }
}
