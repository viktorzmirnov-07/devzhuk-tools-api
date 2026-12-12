// Run against either provider with POKER_TEST_API_URL and POKER_TEST_ADMIN_PASSWORD.
const assert = require('node:assert/strict');
const base = process.env.POKER_TEST_API_URL;
assert.ok(base && ['localhost', '127.0.0.1'].includes(new URL(base).hostname), 'Use a local test API');

const seats = [];
async function request(browser, path, method = 'GET', body, status = 200) {
  const response = await fetch(base + '/api/poker/rooms' + path, {
    method,
    headers: {
      'Content-Type': 'application/json',
      ...(browser.cookie ? { Cookie: browser.cookie } : {}),
      ...(browser.token ? { Authorization: 'Bearer ' + browser.token } : {}),
    },
    body: body ? JSON.stringify(body) : undefined,
  });
  const cookie = response.headers.getSetCookie().find(value => value.startsWith('devzhuk-visitor='));
  if (cookie) browser.cookie = cookie.split(';')[0];
  const result = await response.text();
  assert.equal(response.status, status, method + ' ' + path + ': ' + result);
  return result ? JSON.parse(result) : null;
}

async function metrics() {
  const response = await fetch(base + '/api/admin/metrics', {
    headers: {
      Authorization: 'Basic ' + Buffer.from('admin:' + process.env.POKER_TEST_ADMIN_PASSWORD).toString('base64'),
    },
  });
  assert.equal(response.status, 200);
  return response.json();
}

async function create(options = {}) {
  const browser = {};
  const joined = await request(browser, '', 'POST', {
    name: 'Host', gameName: 'Storage regression', deck: 'fibonacci', ...options,
  });
  Object.assign(browser, { token: joined.token, code: joined.code });
  seats.push(browser);
  return browser;
}

async function join(host, name, appearance) {
  const browser = {};
  const joined = await request(browser, '/' + host.code + '/join', 'POST', { name, appearance });
  Object.assign(browser, { token: joined.token, code: joined.code });
  seats.push(browser);
  return browser;
}

(async () => {
  try {
    const before = await metrics();
    const defaultLook = { model: 'regular', hat: 'beanie', glasses: 'round', beard: 'none', skin: 'honey', outfit: 'teal', garment: 'tee', hair: 'waves', hairColor: 'espresso' };
    const legacyHostLook = { model: 'guest', hat: 'fedora', glasses: 'aviator', beard: 'handlebar', skin: 'espresso', outfit: 'midnight' };
    const hostLook = { ...legacyHostLook, garment: 'hoodie', hair: 'crop', hairColor: 'espresso' };
    const guestLook = { ...defaultLook, hat: 'flat-cap', glasses: 'browline', outfit: 'ivory', garment: 'blouse', hair: 'bob', hairColor: 'copper' };
    await request({}, '', 'POST', { name: 'Invalid', appearance: { ...guestLook, beard: 'stubble' } }, 400);
    const host = await create({ appearance: legacyHostLook });
    const path = '/' + host.code;
    await request({}, path + '/join', 'POST', { name: 'Invalid', appearance: { ...guestLook, garment: 'hoodie' } }, 400);
    const guests = await Promise.all(Array.from({ length: 8 }, (_, index) =>
      join(host, 'Guest ' + index, index === 0 ? guestLook : undefined)));
    const players = await request(host, path);
    assert.equal(players.players.length, 9, 'Concurrent joins must keep every seat');
    assert.equal(new Set(players.players.map(player => player.id)).size, 9);
    const player = (room, name) => room.players.find(seat => seat.name === name);
    assert.deepEqual(player(players, 'Host').appearance, hostLook);
    assert.deepEqual(player(players, 'Guest 0').appearance, guestLook);
    assert.deepEqual(player(players, 'Guest 1').appearance, defaultLook);
    assert.ok(players.players.every(seat => seat.lastSipRound === 0));
    assert.equal(players.lightsOff, false);
    assert.equal(players.windowCleaner, null);
    await request({}, path + '/avatar-flames', 'POST', undefined, 401);
    const flames = await request(guests[0], path + '/avatar-flames', 'POST');
    assert.ok(flames.avatarFlames.id > 0 && flames.avatarFlames.elapsedMs >= 0);
    const flamesExpireAt = Date.now() + 12_000 - flames.avatarFlames.elapsedMs;
    assert.equal(flames.avatarFlames.playerId, player(players, 'Guest 0').id);
    assert.equal(flames.avatarFlames.playerId, flames.playerId);
    assert.equal(flames.version, players.version + 1);
    const observedFlames = (await request(host, path)).avatarFlames;
    assert.equal(observedFlames.id, flames.avatarFlames.id);
    assert.equal(observedFlames.playerId, flames.avatarFlames.playerId);
    const cooledDown = await request(host, path + '/avatar-flames', 'POST');
    assert.equal(cooledDown.avatarFlames.id, flames.avatarFlames.id);
    assert.equal(cooledDown.version, flames.version);
    assert.equal(players.cabinetOpen, false);
    await request({}, path + '/cabinet', 'PUT', { open: true }, 401);
    await request(guests[0], path + '/cabinet', 'PUT', {}, 400);
    const open = await request(guests[0], path + '/cabinet', 'PUT', { open: true });
    assert.equal((await request(host, path)).cabinetOpen, true);
    assert.equal((await request(host, path + '/cabinet', 'PUT', { open: true })).version, open.version);
    assert.equal((await request(guests[1], path + '/cabinet', 'PUT', { open: false })).cabinetOpen, false);
    assert.equal((await request(guests[0], path)).cabinetOpen, false);
    await request({}, path + '/lights', 'PUT', { off: true }, 401);
    await request(guests[0], path + '/lights', 'PUT', {}, 400);
    const dark = await request(guests[0], path + '/lights', 'PUT', { off: true });
    assert.equal((await request(host, path)).lightsOff, true);
    assert.equal((await request(host, path + '/lights', 'PUT', { off: true })).version, dark.version);
    await request(host, path + '/lights', 'PUT', { off: false });
    await request({}, path + '/window-cleaner', 'POST', {}, 401);
    const visit = await request(guests[0], path + '/window-cleaner', 'POST', {});
    assert.ok(visit.windowCleaner.id > 0 && visit.windowCleaner.elapsedMs >= 0);
    const repeat = await request(host, path + '/window-cleaner', 'POST', {});
    assert.equal(repeat.windowCleaner.id, visit.windowCleaner.id);
    assert.equal(repeat.version, visit.version);
    const stylePath = path + '/appearance';
    const edited = { ...hostLook, hat: 'visor', glasses: 'sunglasses', beard: 'short-boxed', skin: 'bronze', outfit: 'burgundy', garment: 'bomber', hair: 'quiff', hairColor: 'silver' };
    await request({}, stylePath, 'PUT', { appearance: edited }, 401);
    for (const invalid of [null, {}, { ...edited, glasses: 'unknown' }, { ...edited, hair: 'pixie' }, { ...edited, hairColor: 'unknown' },
      { ...guestLook, beard: 'short-boxed' }, { ...guestLook, hair: 'quiff' }])
      await request(guests[0], stylePath, 'PUT', { appearance: invalid }, 400);
    const stillGuest = await request(host, path);
    assert.equal(stillGuest.version, repeat.version);
    assert.deepEqual(player(stillGuest, 'Guest 0').appearance, guestLook);
    const changed = await request(guests[0], stylePath, 'PUT', { appearance: edited });
    assert.ok(changed.version > stillGuest.version);
    const unchanged = await request(guests[0], stylePath, 'PUT', { appearance: edited });
    assert.equal(unchanged.version, changed.version);
    const observed = await request(host, path);
    assert.deepEqual(player(observed, 'Guest 0').appearance, edited);
    assert.deepEqual(player(observed, 'Host').appearance, hostLook);
    const resumed = await request(guests[0], path + '/join', 'POST', { name: 'New tab', appearance: defaultLook });
    assert.deepEqual(player(resumed.room, 'Guest 0').appearance, edited, 'Resume preserves the server look');
    await request(guests[0], path + '/vote', 'PUT', { round: 1, vote: '8' });
    await request(guests[0], path + '/vote', 'PUT', { round: 1, vote: null });
    const withdrawn = player(await request(host, path), 'Guest 0');
    assert.deepEqual([withdrawn.lastSipRound, withdrawn.hasVoted, withdrawn.vote], [1, false, null]);
    await request(host, path + '/story', 'PUT', { round: 1, story: 'Shared story' });
    await Promise.all([host, ...guests].map((browser, index) =>
      request(browser, path + '/vote', 'PUT', { round: 1, vote: index % 2 ? '5' : '0' })));
    const hidden = await request(host, path);
    assert.equal(hidden.story, 'Shared story');
    assert.ok(hidden.players.every(player => player.hasVoted && player.vote === null), 'Other cards remain private');
    assert.ok(hidden.players.every(player => player.lastSipRound === 1), 'One sip per player per round');
    await request(guests[0], path + '/reveal', 'POST', { round: 1 }, 403);
    await request(host, path + '/reveal', 'POST', { round: 1 });
    assert.ok((await request(guests[0], path)).players.every(player => player.vote !== null));
    await request(host, path + '/reveal', 'POST', { round: 1 });
    const after = await metrics();
    assert.equal(after.roomsCreated, before.roomsCreated + 1);
    assert.equal(after.uniqueUsers, before.uniqueUsers + 9);
    assert.equal(after.playerSessions, before.playerSessions + 9);
    assert.equal(after.roundsRevealed, before.roundsRevealed + 1, 'Repeated reveal counts once');
    assert.equal(after.votesRevealed, before.votesRevealed + 9);
    await request(host, path + '/next', 'POST', { round: 1 });
    await request(guests[0], path + '/vote', 'PUT', { round: 1, vote: '8' }, 409);
    const next = await request(host, path);
    assert.equal(next.round, 2);
    assert.equal(next.story, '');
    assert.ok(next.players.every(player => !player.hasVoted));
    assert.ok(next.players.every(player => player.lastSipRound === 1), 'Polls spanning a reveal still see the sip');
    await request(guests[0], path + '/vote', 'PUT', { round: 2, vote: '13' });
    const nextVote = player(await request(host, path), 'Guest 0');
    assert.deepEqual([nextVote.lastSipRound, nextVote.vote], [2, null]);

    const auto = await create({ autoReveal: true, deck: 'custom', customCards: ['S', 'L'] });
    const autoPath = '/' + auto.code;
    const soloFlames = await request(auto, autoPath + '/avatar-flames', 'POST');
    assert.equal(soloFlames.avatarFlames.playerId, soloFlames.playerId);
    const other = await join(auto, 'Other');
    await request(auto, autoPath + '/vote', 'PUT', { round: 1, vote: 'S' });
    const automatic = await request(other, autoPath + '/vote', 'PUT', { round: 1, vote: 'L' });
    assert.equal(automatic.revealed, true);
    assert.deepEqual(automatic.players.map(player => player.vote), ['S', 'L']);
    await request(auto, autoPath + '/players/me', 'DELETE', undefined, 204);
    const promoted = await request(other, autoPath);
    assert.equal(promoted.hostId, promoted.playerId);

    // Expiry is discovered by the background worker without another request to this room.
    const departing = await create();
    const activeBefore = (await metrics()).activeRooms;
    const response = await fetch(base + '/api/poker/rooms/' + departing.code + '/players/me/disconnect', {
      method: 'POST',
      headers: { Origin: 'http://localhost:3000', 'Content-Type': 'application/x-www-form-urlencoded' },
      body: new URLSearchParams({ token: departing.token }),
    });
    assert.equal(response.status, 204);
    const deadline = Date.now() + 16000;
    while (Date.now() < deadline && (await metrics()).activeRooms === activeBefore)
      await new Promise(resolve => setTimeout(resolve, 1500));
    assert.equal((await metrics()).activeRooms, activeBefore - 1, 'Background presence cleanup closes an empty room');
    await request(departing, '/' + departing.code, 'GET', undefined, 404);
    // Presence cleanup can finish before the fire. Wait only for the remaining lifetime.
    const remaining = flamesExpireAt - Date.now();
    if (remaining > 0) await new Promise(resolve => setTimeout(resolve, remaining + 50));
    assert.equal((await request(host, path)).avatarFlames, null, 'Expired avatar flames do not replay');
    assert.equal((await request(host, path)).windowCleaner, null, 'A completed cleaner visit does not replay');
    console.log('PASS: shared avatar flames and cooldown, lighting, cleaner visits, appearances, rejoin, sip rounds, concurrent joins/votes, privacy, permissions, metrics, rounds, automatic reveal, host handoff, presence expiry.');
  } finally {
    for (const browser of seats)
      await request(browser, '/' + browser.code + '/players/me', 'DELETE', undefined, 204).catch(() => {});
  }
})().catch(error => { console.error(error); process.exitCode = 1; });
