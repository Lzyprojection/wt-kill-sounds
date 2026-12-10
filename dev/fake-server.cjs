const http = require('node:http')
const fs = require('node:fs')
const path = require('node:path')

const PORT = 18111
const LOG = path.join(process.env.LOCALAPPDATA || '', 'WtKillSounds', 'fake-server.log')

function log(line) {
  try { fs.appendFileSync(LOG, line + '\n') } catch {}
}

let damage = [
  { id: 1, time: 1, msg: 'EnemyA (T-34) set afire EnemyB (T-34)', sender: '', enemy: true, mode: '' },
]

const server = http.createServer((req, res) => {
  const url = new URL(req.url, 'http://127.0.0.1')
  res.setHeader('content-type', 'application/json')
  if (url.pathname === '/indicators') {
    res.end(JSON.stringify({ valid: true, army: 'tank' }))
    return
  }
  if (url.pathname === '/hudmsg') {
    res.end(JSON.stringify({ damage: damage, events: [] }))
    return
  }
  res.statusCode = 404
  res.end('{}')
})

server.listen(PORT, '127.0.0.1', () => log('listening on ' + PORT))

let nextId = 2

function pushKill(label) {
  damage.push({
    id: nextId,
    time: nextId,
    msg: '玩家甲 (M1A2 SEP V2) destroyed ' + label + ' (T-72)',
    sender: '',
    enemy: true,
    mode: '',
  })
  nextId += 1
  log('pushed ' + label)
}

[0, 1, 2, 3, 4].forEach((offset) => {
  setTimeout(() => pushKill('Streak' + (offset + 1)), 4000 + offset * 900)
})

setTimeout(() => pushKill('AfterGap'), 17000)

setTimeout(() => {
  server.close()
  log('server closed')
  process.exit(0)
}, 21000)
