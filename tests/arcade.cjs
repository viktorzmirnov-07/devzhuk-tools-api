// Run with POKER_TEST_API_URL=http://127.0.0.1:5081 node tests/arcade.cjs
// Use a disposable SQLite or PostgreSQL database. The test removes its alias and seats.
const assert = require('node:assert/strict');
const { randomBytes } = require('node:crypto');
const base = process.env.POKER_TEST_API_URL;
assert.ok(URL.canParse(base) && ['localhost', '127.0.0.1', '[::1]'].includes(new URL(base).hostname),
  'Use a local test API');
const rooms = new URL(base).origin + '/api/poker/rooms';
const seats = new Set();
const alias = 'Player-' + randomBytes(6).toString('hex');
const snake = { game: 'snake', seed: 1, moves: 'lttttttuttltt', score: 20 };
const blocks = { game: 'blocks', seed: 42, moves: 'llltxrurrrrxldxrrxlllxurxrx', score: 122 };

async function request(seat, path, method = 'GET', body, expected = 200) {
  const response = await fetch(rooms + (seat.room ? '/' + seat.room : '') + path, {
    method, redirect: 'error', signal: AbortSignal.timeout(10000),
    headers: {
      ...(body && { 'Content-Type': 'application/json' }),
      ...(seat.cookie && { Cookie: seat.cookie }),
      ...(seat.token && { Authorization: 'Bearer ' + seat.token }),
    },
    body: body && JSON.stringify(body),
  });
  const cookie = response.headers.getSetCookie().find(value => value.startsWith('devzhuk-visitor='));
  if (cookie) seat.cookie = cookie.split(';')[0];
  // Avoid logging credentials, recovery codes or room IDs on failures.
  assert.equal(response.status, expected, method + ' ' + path + ' expected ' + expected + ', got ' + response.status);
  if (expected !== 200) { await response.body?.cancel(); return; }
  return response.json();
}

async function enter(room, cookie) {
  const seat = { room, cookie };
  const joined = await request(seat, room ? '/join' : '', 'POST',
    { name: 'Same name', deck: 'fibonacci', gameName: 'Arcade test' });
  Object.assign(seat, { room: joined.code, token: joined.token });
  seats.add(seat);
  return seat;
}

async function leave(seat) {
  await request(seat, '/players/me', 'DELETE', undefined, 204);
  seats.delete(seat);
}

const read = (seat, game = 'snake') => request(seat, '/arcade/' + game);
const write = (seat, action, body, status = 204) => request(seat, '/arcade/' + action, 'PUT', body, status);
const stats = ({ profile }) => [profile.snake, profile.blocks, profile.wins, profile.draws, profile.losses];

async function playDuel(host, guest) {
  const play = async (seat, body) => (await request(seat, '/tic-tac-toe', 'POST', body)).ticTacToe.games[0];
  await play(host, { action: 'join' });
  let game = await play(guest, { action: 'join' });
  const finish = async (players, cells, result) => {
    let move, seat;
    for (const [index, cell] of cells.entries()) {
      move = { action: 'move', gameId: game.id, revision: game.revision, cell };
      seat = players[index % 2];
      game = await play(seat, move);
    }
    assert.equal(game.result, result);
    await request(seat, '/tic-tac-toe', 'POST', move, 409);
  };
  await finish([host, guest], [0, 3, 1, 4, 2], 'X');
  for (const seat of [host, guest])
    game = await play(seat, { action: 'rematch', gameId: game.id, revision: game.revision });
  await finish([guest, host], [0, 1, 2, 4, 3, 5, 7, 6, 8], 'draw');
}

(async () => {
  try {
    const host = await enter();
    const guest = await enter(host.room);
    for (const seat of [{ ...host, cookie: undefined }, { ...host, token: undefined }, { ...host, cookie: guest.cookie }])
      await request(seat, '/arcade/snake', 'GET', undefined, 401);

    const fresh = await read(host);
    const { key } = fresh.profile;
    assert.ok(key && !fresh.profile.hasCode && fresh.profile.alias === null && fresh.mine.rank === null);
    assert.ok(!fresh.leaders.some(entry => entry.isMe));
    await write(host, 'score', { key, ...snake, score: 30 }, 400);
    await write(host, 'score', { key, ...blocks, moves: 'x' }, 400);
    assert.deepEqual(stats(await read(host)), [0, 0, 0, 0, 0]);
    await write(host, 'score', { key, ...snake });
    await write(host, 'score', { key, ...snake, score: 10, moves: 'tttttt' });
    await write(host, 'score', { key, ...blocks, moves: 'l'.repeat(32767) + 'x', score: 3 });
    await write(host, 'score', { key, ...blocks, moves: 'l'.repeat(32768) + 'x', score: 3 }, 400);
    await write(host, 'score', { key, ...blocks });
    await playDuel(host, guest);
    const scores = [20, 122, 1, 1, 0];
    const privateBoard = await read(host);
    assert.deepEqual(stats(privateBoard), scores);
    assert.ok(privateBoard.mine.rank === null && !privateBoard.leaders.some(entry => entry.isMe));
    assert.deepEqual(stats(await read(guest)), [0, 0, 0, 1, 1]);
    const retired = await request(host, '/arcade/code', 'POST', { key });
    const { code } = await request(host, '/arcade/code', 'POST', { key });
    assert.ok(code && (await read(host)).profile.hasCode);
    assert.ok(code !== retired.code);
    const guestKey = (await read(guest)).profile.key;
    await write(guest, 'restore', { key: guestKey, code: retired.code }, 400);
    try {
      await write(guest, 'visibility', { key: guestKey, alias });
      await write(host, 'visibility', { key, alias: alias.toLowerCase() }, 409);
      assert.equal((await read(host)).profile.alias, null);
      const ranked = (await read(guest, 'tic-tac-toe')).mine;
      assert.ok(ranked.rank > 0 && ranked.wins === 0 && ranked.draws === 1 && ranked.losses === 1);
    } finally { await write(guest, 'visibility', { key: guestKey, alias: null }); }

    // Close the original poker room entirely, then return in a fresh session.
    await leave(guest);
    await leave(host);
    const owner = await enter(undefined, host.cookie);
    assert.deepEqual(stats(await read(owner)), scores);
    const observer = await enter();
    const device = await enter(observer.room, guest.cookie);
    const old = (await read(device)).profile.key;
    await write(device, 'restore', { key: old, code: '0'.repeat(32) }, 400);
    await write(device, 'restore', { key: old, code }, 409);
    await request(device, '/arcade/code', 'POST', { key: old });
    await write(device, 'restore', { key: old, code });
    assert.deepEqual(stats(await read(device)), scores);
    await write(device, 'score', { key: old, ...snake }, 409);
    await write(device, 'visibility', { key: old, alias }, 409);

    // Two seats linked to the same recovery profile cannot earn wins from each other.
    const samePlayer = await enter(observer.room, owner.cookie);
    await playDuel(samePlayer, device);
    assert.deepEqual(stats(await read(owner)), scores);

    try {
      await write(owner, 'visibility', { key, alias });
      for (const game of ['snake', 'blocks', 'tic-tac-toe']) {
        const linked = await read(device, game);
        assert.ok(linked.mine.rank > 0 && linked.mine.alias === alias && linked.mine.isMe);
        const visible = await read(observer, game);
        const entries = visible.leaders.filter(entry => entry.alias === alias);
        assert.equal(entries.length, 1);
        const [entry] = entries;
        assert.deepEqual(Object.keys(entry).sort(), ['alias', 'draws', 'isMe', 'losses', 'rank', 'score', 'wins']);
        assert.ok(!entry.isMe && entry.rank === linked.mine.rank);
        if (game === 'tic-tac-toe') assert.deepEqual([entry.wins, entry.draws, entry.losses], [1, 1, 0]);
        else assert.equal(entry.score, game === 'snake' ? 20 : 122);
        const publicData = JSON.stringify(visible);
        assert.ok(![code, key, old, device.token, owner.token].some(value => publicData.includes(value)),
          'Private credentials must stay out of public standings');
      }
    } finally {
      await write(owner, 'visibility', { key, alias: null });
    }
    for (const game of ['snake', 'blocks', 'tic-tac-toe'])
      assert.ok(!(await read(observer, game)).leaders.some(entry => entry.alias === alias));
    assert.deepEqual(stats(await read(device)), scores);
    console.log('PASS: arcade authentication, verified scores, duel results, persistence, recovery and opt-in privacy.');
  } finally {
    for (const seat of seats) await leave(seat).catch(() => { process.exitCode = 1; });
  }
})().catch(error => {
  console.error(error instanceof assert.AssertionError ? error.message : 'Local API request failed');
  process.exitCode = 1;
});
