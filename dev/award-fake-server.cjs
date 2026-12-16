/**
 * Fake War Thunder server for the desktop app's award announcements.
 *
 * Serves /indicators and /hudmsg on 18114, then pushes award lines after
 * 2.5 s so the app's first poll only establishes its baseline.
 *
 *   node dev/award-fake-server.cjs
 */
const http = require('node:http')
const fs = require('node:fs')
const path = require('node:path')

const PORT = Number(process.env.WTK_PORT || 18114)
const LOG = path.join(process.env.LOCALAPPDATA || '', 'WtKillSounds', 'award-fake-server.log')

function log(line) {
  try {
    fs.appendFileSync(LOG, new Date().toLocaleTimeString() + '  ' + line + '\n')
  } catch {}
}

let events = []
let damage = []

const awards = [
  '玩家甲（T-34）获得成就 “先拔头筹！”',
  '别人（T-34）获得成就 “双杀！”',
  '玩家甲（T-34）获得成就 “连杀 ×4！”',
  '玩家甲 (T-34) has achieved "First Strike!"',
  'Dogbolter (HMS Rodney) has delivered the first strike!',
]

const ARMY = process.env.WTK_ARMY || 'air'
const ATTACKER = ARMY === 'air' ? 'F-16C' : 'M4A2'
const NORMAL_KILL = ARMY === 'air'
  ? '玩家甲 (' + ATTACKER + ') shot down Bandit (Su-27)'
  : '玩家甲 (' + ATTACKER + ') destroyed Bandit (Su-27)'

const kills = [
  'Squadmate (F-16C) destroyed weapons/aim_120c/short',
  '玩家甲 (' + ATTACKER + ') destroyed Howitzer',
  'Stranger (F-16C) destroyed BTR-152A',
  NORMAL_KILL,
]

const server = http.createServer((req, res) => {
  const url = new URL(req.url, 'http://127.0.0.1')
  res.setHeader('content-type', 'application/json')
  if (url.pathname === '/indicators') {
    res.end(JSON.stringify({ valid: true, army: ARMY }))
    return
  }
  if (url.pathname === '/hudmsg') {
    res.end(JSON.stringify({ damage, events }))
    return
  }
  res.statusCode = 404
  res.end('{}')
})

server.listen(PORT, '127.0.0.1', () => log('listening on ' + PORT))

setTimeout(() => {
  // English clients report award lines in the damage feed, so put most of
  // them there; one duplicate goes to events to exercise de-duplication.
  const damageLines = kills.slice()
  awards.forEach((msg) => damageLines.push(msg))
  events = [{
    id: 1,
    time: 1,
    msg: awards[0],
    sender: '',
    enemy: false,
    mode: '',
  }]
  damage = damageLines.map((msg, index) => ({
    id: index + 1,
    time: index + 1,
    msg,
    sender: '',
    enemy: true,
    mode: '',
  }))
  log('pushed ' + events.length + ' event lines, ' + damage.length + ' damage lines')
}, 2500)

setTimeout(() => {
  server.close()
  log('closed')
  process.exit(0)
}, 12000)
