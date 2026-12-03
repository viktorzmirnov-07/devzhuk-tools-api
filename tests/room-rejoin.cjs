// Run against a local API with a test PostgreSQL or SQLite database:
// POKER_TEST_API_URL=http://127.0.0.1:5199 POKER_TEST_ADMIN_PASSWORD=... node tests/room-rejoin.cjs
const assert = require('node:assert/strict');
const base = process.env.POKER_TEST_API_URL;
assert.ok(base && ['localhost', '127.0.0.1'].includes(new URL(base).hostname), 'Use a local test API');
const sessions = new Map();
async function request(visitor, path, method = 'GET', body, token, status = 200) {
  const response = await fetch(base + '/api/poker/rooms' + path, {
    method, headers: { 'Content-Type': 'application/json', ...(visitor.cookie ? { Cookie: visitor.cookie } : {}),
      ...(token ? { Authorization: 'Bearer ' + token } : {}) }, body: body ? JSON.stringify(body) : undefined,
  });
  const cookie = response.headers.getSetCookie().find(value => value.startsWith('devzhuk-visitor='));
  if (cookie) visitor.cookie = cookie.split(';')[0];
  assert.equal(response.status, status, method + ' ' + path);
  return status === 204 ? null : response.json();
}
async function metrics() {
  const response = await fetch(base + '/api/admin/metrics', { headers: {
    Authorization: 'Basic ' + Buffer.from('admin:' + process.env.POKER_TEST_ADMIN_PASSWORD).toString('base64'),
  }});
  assert.equal(response.status, 200); return response.json();
}
function track(visitor, joined) {
  sessions.set(joined.token, {visitor, ...joined}); return joined;
}
(async () => {
  try {
    const browser = {};
    const host = track(browser, await request(browser, '', 'POST', {name: 'Alex', gameName: 'Seat regression', deck: 'fibonacci'}));
    const path = '/' + host.code;
    await request(browser, path + '/vote', 'PUT', {round: 1, vote: '5'}, host.token);
    const before = await metrics();
    const repeated = await Promise.all(Array.from({length: 8}, () => request(browser, path + '/join', 'POST', {name: 'Changed name'})));
    for (const join of repeated) {
      assert.equal(join.token, host.token, 'Existing tab token stays valid');
      assert.equal(join.room.playerId, host.room.playerId);
      assert.equal(join.room.hostId, host.room.hostId);
      assert.equal(join.room.yourVote, '5');
      assert.equal(join.room.players.length, 1);
      assert.equal(join.room.players[0].name, 'Alex');
      assert.equal(join.room.players[0].seatIndex, 0);
    }
    assert.deepEqual(await metrics(), before, 'Repeated joins do not inflate metrics');
    const otherBrowser = {};
    const guest = track(otherBrowser, await request(otherBrowser, path + '/join', 'POST', {name: 'Alex'}));
    assert.notEqual(guest.room.playerId, host.room.playerId, 'Identical names do not share seats');
    assert.equal(guest.room.players.length, 2);
    const guestAgain = await request(otherBrowser, path + '/join', 'POST', {name: 'Alex'});
    assert.equal(guestAgain.token, guest.token);
    await request(browser, path + '/reveal', 'POST', {round: 1}, host.token);
    assert.equal((await request(browser, path + '/join', 'POST', {name: 'Alex'})).room.yourVote, '5');
    for (let index = 0; index < 30; index++) {
      const person = {};
      track(person, await request(person, path + '/join', 'POST', {name: 'Guest ' + index}));
    }
    const {room: fullRoom} = await request(browser, path + '/join', 'POST', {name: 'Alex'});
    assert.equal(fullRoom.players.length, 32, 'Full rooms still allow existing seats to resume');
    const seats = new Map(fullRoom.players.map(p => [p.id, p.seatIndex]));
    assert.deepEqual([...seats.values()], Array.from({length: 32}, (_, i) => i));
    await request({}, path + '/join', 'POST', {name: 'Extra guest'}, undefined, 409);
    await request(otherBrowser, path + '/players/me', 'DELETE', undefined, guest.token, 204);
    sessions.delete(guest.token);
    const returned = track(otherBrowser, await request(otherBrowser, path + '/join', 'POST', {name: 'Alex'}));
    assert.notEqual(returned.room.playerId, guest.room.playerId, 'Explicitly leaving releases the seat');
    assert.equal(returned.room.players.find(p => p.id === returned.room.playerId).seatIndex, seats.get(guest.room.playerId));
    const after = (await request(browser, path, 'GET', undefined, host.token)).players;
    assert.deepEqual(after, returned.room.players, 'Fresh and existing clients have identical seat assignments');
    for (const p of after.filter(p => p.id !== returned.room.playerId)) assert.equal(p.seatIndex, seats.get(p.id));
    console.log('PASS: concurrent rejoin, stable authentication/vote/host, separate browser identities, unchanged metrics, full-room resume, explicit leave and return.');
  } finally {
    for (const entry of sessions.values()) await request(entry.visitor, '/' + entry.code + '/players/me', 'DELETE', undefined, entry.token, 204).catch(() => {});
  }
})().catch(error => {console.error(error); process.exitCode = 1;});
