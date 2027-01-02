'use strict';
const $ = id => document.getElementById(id);
let logGame, logTick = 0;
const show = id => {
  $('journal').hidden = !(id === 'match' || (id === 'lobby' && logGame && logGame === me.profile.lastGame));
  for (const section of document.querySelectorAll('section')) section.hidden = section.id !== id;
};
const notice = message => $('notice').textContent = message;
function button(parent, label, click) {
  const b = document.createElement('button');
  b.textContent = label;
  b.onclick = click;
  parent.append(b);
  return b;
}

let socket, menu, me, view, timer, busy = false;
const replies = [];
const errors = {
  'invalid-name': 'Недопустимое имя',
  'invalid-dsl': 'Проверьте имена, значения и повторы параметров DSL',
  'invalid-request': 'Недопустимый размер команды',
  'invalid-rules': 'Недопустимые значения или сочетание настроек',
  'room-unavailable': 'Комната уже заполнена или закрыта',
  'stale-game-or-tick': 'Такт уже завершён',
  'limit': 'Приказ на этот такт уже принят',
  'no-ammo': 'Не хватает снарядов',
  'no-fuel': 'Не хватает топлива',
  'heading': 'Стрелять можно только по горизонтали или вертикали',
  'no-displacement': 'Корабль не может сдвинуться',
  'wall': 'Граница карты',
  'ally': 'Путь занят союзником',
  'delivering': 'Снабжение уже в пути',
  'cooldown': 'Снабжение ещё недоступно',
  'respawning': 'Во время защиты после возрождения стрелять нельзя',
  'already-participating': 'Вы уже в комнате или в матче',
  'storage-unavailable': 'Хранилище недоступно',
  'match-aborted': 'Матч отменён',
  'busy': 'Сервер занят'
};
function send(request) {
  const text = typeof request === 'string' ? request : JSON.stringify(request);
  return new Promise((resolve, reject) => {
    if (new TextEncoder().encode(text).length > menu.messageBytes)
      return reject(new Error('Превышен лимит сообщения'));
    socket.send(text);
    replies.push({resolve, reject});
  });
}
function check(reply) {
  if (reply.error) throw new Error(errors[reply.error] || reply.error);
  return reply;
}
async function login(register) {
  if (busy) return;
  busy = true;
  notice('');
  try {
    menu = await (await fetch('/settings')).json();
    if (register) {
      const response = await fetch('/register', {
        method: 'POST', headers: {'Content-Type':'application/json'},
        body: JSON.stringify({name: $('name').value})
      });
      const data = check(await response.json());
      $('token').value = data.token;
    }
    const token = $('token').value.trim();
    const url = new URL('/browser', location.href);
    url.protocol = location.protocol === 'https:' ? 'wss:' : 'ws:';
    socket = new WebSocket(url);
    socket.onmessage = event => replies.shift().resolve(JSON.parse(event.data));
    socket.onclose = () => {
      clearTimeout(timer);
      for (const r of replies.splice(0)) r.reject(new Error('Соединение закрыто'));
      notice(me ? 'Соединение закрыто' : 'Ошибка входа');
      logGame = null;
      cancelAnimationFrame(frame);
      me = view = ending = null;
      show('');
      $('login').hidden = false;
      $('account').hidden = true;
      busy = false;
    };
    socket.onopen = () => {
      socket.send(token);
      busy = false;
      refresh();
    };
  } catch (error) {
    notice('Ошибка. ' + error.message);
    busy = false;
  }
}
$('register').onsubmit = e => { e.preventDefault(); login(true); };
$('signin').onsubmit = e => { e.preventDefault(); login(false); };
$('logout').onclick = () => { sessionStorage.removeItem('token'); location.reload(); };
$('copy').onclick = async () => {
  try {
    await navigator.clipboard.writeText(sessionStorage.token);
    notice('Токен скопирован');
  } catch { notice('Копирование доступно через HTTPS или localhost'); }
};

const labels = {
  duration:'Матч, с', maxHull:'Прочность', maxFuel:'Топливо', maxAmmo:'Боезапас',
  fuelPerMove:'Расход за ход', ammoPerShot:'Расход за выстрел', scorePerDeath:'Очки за гибель',
  torpedoDamage:'Урон торпеды', collisionDamage:'Урон столкновения', meteorDamage:'Урон метеорита',
  obstacleDamage:'Урон препятствия', deliverySeconds:'Доставка, с', deliveryCooldown:'Перерыв, с',
  meteorInterval:'Метеориты, с', meteorRadius:'Радиус метеорита', meteorShape:'Форма метеорита',
  shipSpeed:'Клеток за ход', torpedoSpeed:'Торпеда, кл/с', initialHullFraction:'Доля прочности',
  initialFuelFraction:'Доля топлива', initialAmmoFraction:'Доля боезапаса'
};
let size;
function mode(dsl) {
  $('menu').hidden = dsl;
  $('dsl').hidden = !dsl;
  $('buttons').setAttribute('aria-pressed', !dsl);
  $('text').setAttribute('aria-pressed', dsl);
  notice('');
}
function edit() {
  show('editor');
  mode(false);
  $('sizes').textContent = 'Команды ';
  function choose(n) {
    size = n;
    for (const b of $('sizes').children) b.setAttribute('aria-pressed', b.value === String(n));
  }
  for (const n of menu.sizes) button($('sizes'), n+'×'+n, () => choose(n)).value = n;
  choose(menu.sizes[0]);
  $('source').value = 'size = ' + size + '\n';
  $('reference').textContent = 'size = ' + menu.sizes.join(' или ');
  $('fields').replaceChildren();
  for (const f of menu.fields) {
    const row = document.createElement('label');
    const title = document.createElement('span');
    title.textContent = labels[f.name] || f.name;
    row.append(title);
    const input = document.createElement(f.choices ? 'select' : 'input');
    input.name = f.name;
    if (f.choices) {
      for (const v of f.choices) input.add(new Option(v,v));
      row.append(input);
    } else {
      input.type = 'number';
      input.step = f.step;
      input.required = f.value != null;
      if (!input.required) input.placeholder = 'Авто';
      const change = direction => {
        if (!input.value) input.value = $('fields').querySelector('[name=maxHull]').value;
        input.stepUp(direction);
      };
      button(row, '−', () => change(-1));
      row.append(input);
      button(row, '+', () => change(1));
    }
    input.value = f.value ?? '';
    $('fields').append(row);
    $('reference').textContent += '\n'+f.name+' = '+(f.choices?.join(' или ') ?? f.value ?? 'авто (пропустить)')+' — '+title.textContent;
  }
}
function settings() {
  if (!$('dsl').hidden) return $('source').value;
  const lines = ['size = '+size];
  for (const input of $('fields').querySelectorAll('input,select')) {
    if (input.validity.badInput || input.validity.valueMissing) throw new Error(input.name);
    if (input.value !== '') lines.push(input.name+' = '+input.value);
  }
  return lines.join('\n');
}
$('new').onclick = edit;
$('buttons').onclick = () => mode(false);
$('text').onclick = () => mode(true);
$('back').onclick = () => { notice(''); show('lobby'); };
$('submit').onclick = () => refresh(() => 'create\n'+settings());
$('leave').onclick = () => refresh(() => ({op:'leave'}));

function list(rooms) {
  const target = me.room ? $('current') : $('rooms');
  const opened = new Set([...target.querySelectorAll('[open]')].map(d => d.id));
  target.replaceChildren();
  for (const room of rooms) {
    if (me.room && room.id !== me.room) continue;
    const r = room.settings.rules;
    const line = document.createElement('div');
    line.textContent = room.id.slice(0,8)+' · '+r.teamSize+'×'+r.teamSize+' · '+room.count+'/'+(2*r.teamSize)+' ';
    if (!me.room) button(line, 'Войти', () => refresh(() => ({op:'join',room:room.id})));
    const details = document.createElement('details');
    details.id = room.id;
    details.open = opened.has(room.id);
    details.innerHTML = '<summary>Правила</summary><pre></pre>';
    details.lastChild.textContent = menu.fields.map(f => (labels[f.name] || f.name)+' — '+(r[f.name] ?? 'Авто')).join('\n');
    target.append(line, details);
  }
  if (!rooms.length && !me.room) target.textContent = 'Нет комнат';
}
// Во время публикации результата матч уже не принимает запросы.
// Сбрасываем снимок, чтобы следующий опрос начался с me.
let ending;
async function matchRequest(request) {
  const reply = await send(request);
  if (reply.error === 'inactive' || reply.error === 'no-game') {
    if (view) ending = view;
    view = null;
    return null;
  }
  return check(reply);
}

async function refresh(command) {
  if (busy) {
    if (command) notice('Идёт обновление. Повторите действие.');
    return;
  }
  busy = true;
  clearTimeout(timer);
  try {
    if (command) {
      notice('');
      const request = command();
      check(await send(request));
      if (typeof request === 'string') notice('Настройки приняты');
    }
    if (!view) {
      me = check(await send({op:'me'}));
      if ($('login').hidden === false) sessionStorage.token = $('token').value.trim();
      $('login').hidden = true;
      $('account').hidden = false;
      $('profile').textContent = me.profile.name+' · Рейтинг '+me.profile.rating;
    }
    if (me.game) {
      if (logGame !== me.game) {
        logGame = me.game;
        logTick = 0;
        $('events').replaceChildren();
      }
      const next = await matchRequest({op:'state', afterTick:logTick});
      if (!next) return;
      if (!view) { notice(''); $('receipt').textContent = ''; delete $('receipt').dataset.tick; }
      updateFlashes(view || ending, next.state.players, next.state.lastMeteor);
      ending = null;
      view = next;
      show('match');
      appendEvents(next.events, next.state.players);
      logTick = next.state.elapsed;
      draw();
    } else if (command || $('editor').hidden) {
      // После финального такта state закрывается, события приходят в результате.
      if (ending && me.profile.lastGame === ending.game && me.result)
        appendEvents(me.result.finalEvents, ending.state.players);
      if (ending && me.profile.lastGame === ending.game && me.result &&
          updateFlashes(ending, me.result.players, me.result.finalMeteor)) {
        const {rules, obstacles} = ending.state;
        ending = null;
        $('score').textContent = 'Матч завершён · '+me.result.scoreA+' : '+me.result.scoreB;
        $('resources').textContent = $('receipt').textContent = '';
        $('controls').hidden = true;
        renderField(rules, obstacles, me.result.finalMeteor, me.result.players);
        return;
      }
      ending = null;
      const rooms = check(await send({op:'rooms'}));
      show(me.room ? 'waiting' : 'lobby');
      list(rooms);
      if (me.abortedGame) {
        $('result').textContent = 'Матч отменён. Рейтинг не изменился.';
        return;
      }
      const r = me.result;
      const p = r?.players.find(x => x.player === me.profile.id);
      $('result').textContent = p ? 'Последний матч '+r.scoreA+' : '+r.scoreB+
        ' · '+(r.winner === null ? 'Ничья' : r.winner === p.team ? 'Победа' : 'Поражение')+
        ' · Уничтожено '+p.kills+' · Гибелей '+p.deaths : '';
    }
  } catch (error) {
    notice('Ошибка. '+error.message);
  } finally {
    busy = false;
    if (socket.readyState === WebSocket.OPEN)
      timer = setTimeout(refresh, Math.min(menu.idleSeconds*400, view ? 1000/view.state.rules.ticksPerSecond : 1200));
  }
}

const eventNames = {
  move:'Движение', turn:'Поворот', fire:'Выстрел', hit:'Попадание', destroyed:'Корабль уничтожен',
  respawn:'Возрождение', meteor:'Падение метеорита', 'supply-requested':'Запрос снабжения',
  'supply-delivered':'Снабжение доставлено', 'match-ended':'Матч завершён'
};

function appendEvents(events, players) {
  if (!events?.length) return;
  const log = $('events');
  const follow = log.scrollHeight - log.clientHeight - log.scrollTop < 3;
  for (const e of events) {
    const row = document.createElement('div');
    const ship = players.find(p => p.player === e.player);
    let who = '';
    if (ship) {
      const team = players.filter(p => p.team === ship.team);
      who = (ship.team === 0 ? 'А' : 'Б') + (team.indexOf(ship)+1);
      if (ship.player === me.profile.id) {
        who += ' (вы)';
        row.style.fontWeight = 'bold';
      }
      who += ' · ';
    }
    const at = e.kind === 'match-ended' ? '' : ' ('+e.position.x+', '+e.position.y+')';
    row.textContent = e.second.toLocaleString('ru-RU')+' с · '+who+(eventNames[e.kind] || e.kind)+at;
    log.append(row);
  }
  while (log.childElementCount > 200) log.firstChild.remove();
  if (follow) log.scrollTop = log.scrollHeight;
}

const actions = {
  KeyA:['TurnLeft','Влево (A)'], KeyW:['Move','Ход (W)'], KeyD:['TurnRight','Вправо (D)'],
  Space:['Fire','Огонь (пробел)'], KeyE:['RequestSupply','Снабжение (E)']
};
let pending = false;
async function act(action) {
  if (!view || pending) return;
  pending = true;
  for (const button of $('controls').children) button.disabled = true;
  const game = view.game;
  try {
    const current = await matchRequest({op:'state'});
    if (!current || game !== current.game) return;
    const tick = current.state.elapsed + 1;
    $('receipt').textContent = 'Отправлено · '+tick;
    const reply = await matchRequest({op:'act', game, tick, action});
    if (!reply) return;
    $('receipt').textContent = 'Принято · '+reply.queued;
  } catch (error) {
    $('receipt').textContent = 'Ошибка. '+error.message;
  } finally {
    pending = false;
    for (const button of $('controls').children) button.disabled = false;
  }
}
for (const [action,label] of Object.values(actions)) button($('controls'),label,() => act(action));
document.addEventListener('keydown', e => {
  if (!view || !actions[e.code] || e.ctrlKey || e.metaKey || e.altKey) return;
  e.preventDefault();
  if (!e.repeat) act(actions[e.code][0]);
});
function draw() {
  const {state:s,last} = view;
  const r = s.rules;
  const self = s.players.find(p => p.player === me.profile.id);
  const seconds = tick => Math.ceil((tick-s.elapsed)/r.ticksPerSecond);
  $('score').textContent = 'А '+s.scoreA+' : '+s.scoreB+' Б · Осталось '+seconds(r.duration*r.ticksPerSecond)+' с';
  $('resources').textContent = 'Вы в рамке · '+(self.team === 0 ? 'А (чёрные)' : 'Б (белые)')+
    ' · Прочность '+self.hull+' · Топливо '+self.fuel+' · Снаряды '+self.ammo+
    ' · Снабжение '+(self.deliveryAt != null ? 'через '+seconds(self.deliveryAt)+' с' :
    self.supplyReadyAt > s.elapsed ? 'недоступно ещё '+seconds(self.supplyReadyAt)+' с' : 'готово')+
    (self.respawnUntil > s.elapsed ? ' · Защита от торпед, стрельба недоступна ещё '+seconds(self.respawnUntil)+' с' : '');
  if (last && !pending && $('receipt').dataset.tick !== String(last.tick)) {
    $('receipt').dataset.tick = last.tick;
    $('receipt').textContent = (last.refusal ? 'Отклонено · '+(errors[last.refusal] || last.refusal) : 'Выполнено')+' · '+last.tick;
  }
  $('controls').hidden = false;
  const hit = s.lastMeteor;
  const visible = hit && s.elapsed - hit.tick < 2 * r.ticksPerSecond;
  renderField(r, s.obstacles, visible ? hit : null, s.players, s);
}

// Только время начала отрисовки. Координаты остаются в ответе сервера.
const deathTimes = new Map();
let meteorTime = -Infinity;
let frame;
function updateFlashes(previous, players, hit) {
  const now = performance.now();
  if (!previous) {
    deathTimes.clear();
    meteorTime = -Infinity;
    return false;
  }
  let changed = false;
  if (hit && hit.tick !== previous.state.lastMeteor?.tick) {
    meteorTime = now;
    changed = true;
  }
  for (const p of players) {
    const before = previous.state.players.find(other => other.player === p.player);
    if (p.lastDeathPosition && before && p.deaths > before.deaths) {
      deathTimes.set(p.player, now);
      changed = true;
    }
  }
  return changed;
}

function flash(c, position, age, size) {
  const t = age / 420;
  if (!position || !(t >= 0 && t < 1)) return false;
  c.save();
  c.translate(position.x, position.y);
  c.scale(size, size);
  c.globalAlpha = 1 - t*t;
  const radius = .22 + .7 * Math.sqrt(t);
  c.lineWidth = .065;
  c.fillStyle = 'white';
  c.strokeStyle = 'black';
  c.beginPath();
  for (let i = 0; i < 16; i++) {
    const angle = i * Math.PI / 8;
    const length = radius * (i % 2 ? .46 : 1);
    c.lineTo(Math.cos(angle)*length, Math.sin(angle)*length);
  }
  c.closePath();
  c.fill();
  c.stroke();
  c.beginPath();
  c.arc(0, 0, radius * .26, 0, 2*Math.PI);
  c.fillStyle = 'black';
  c.fill();
  c.restore();
  return true;
}

function renderField(r, obstacles, hit, players, state) {
  cancelAnimationFrame(frame);
  $('impact').textContent = hit ? ' · Метеорит ('+hit.center.x+', '+hit.center.y+')' : '';
  function paint() {
    const c = drawMap(r, obstacles, hit);
    if (state) drawShips(c, state);
    const now = performance.now();
    let active = hit && flash(c, hit.center, now - meteorTime, 1.15);
    for (const p of players) {
      if (flash(c, p.lastDeathPosition, now - deathTimes.get(p.player), .85)) active = true;
    }
    if (active) frame = requestAnimationFrame(paint);
  }
  paint();
}

function drawShips(c, s) {
  c.lineWidth = .06;
  for (const p of s.players) {
    c.save();
    c.translate(p.position.x,p.position.y);
    if (p.player === me.profile.id) c.strokeRect(-.46,-.46,.92,.92);
    c.rotate(p.headingDegrees*Math.PI/180);
    c.fillStyle = p.team === 0 ? 'black' : 'white';
    c.beginPath();
    c.moveTo(.36,0); c.lineTo(-.3,-.3); c.lineTo(-.3,.3); c.closePath();
    c.fill(); c.stroke();
    c.restore();
  }
  c.fillStyle = 'black';
  for (const t of s.torpedoes) {
    c.beginPath(); c.arc(t.position.x,t.position.y,.13,0,Math.PI*2); c.fill();
  }
}
function drawMap(r, obstacles, hit) {
  const board = $('board');
  const unit = 36;
  if (board.width !== r.width*unit) board.width = r.width*unit;
  if (board.height !== r.height*unit) board.height = r.height*unit;
  const c = board.getContext('2d');
  c.reset();
  c.setTransform(unit, 0, 0, unit, unit/2, unit/2);
  c.fillStyle = '#888';
  for (const o of obstacles) c.fillRect(o.x-.35,o.y-.35,.7,.7);
  if (!hit) return c;

  const {x,y} = hit.center;
  c.save();
  c.beginPath();
  const radius = r.meteorRadius;
  if (r.meteorShape === 'Circle' && radius > 0) {
    c.arc(x, y, radius, 0, Math.PI*2);
  } else if (radius > 0 && !Number.isInteger(r.shipSpeed)) {
    c.rect(x-radius, y-radius, 2*radius, 2*radius);
  } else {
    // Квадрат включает крайние клетки целиком. При радиусе 0 отмечаем одну клетку.
    c.rect(x-radius-.5, y-radius-.5, 2*radius+1, 2*radius+1);
  }
  c.fillStyle = 'rgba(0,0,0,.2)';
  c.fill();
  c.lineWidth = .09;
  c.stroke();
  c.clip();
  c.strokeStyle = '#555';
  c.lineWidth = .04;
  c.beginPath();
  for (let i = -1; i < r.width+r.height; i += .32) {
    c.moveTo(i, -.5);
    c.lineTo(i-r.height, r.height-.5);
  }
  c.stroke();
  c.fillStyle = 'black';
  c.beginPath();
  c.arc(x, y, .21, 0, Math.PI*2);
  c.fill();
  c.restore();
  return c;
}

if (sessionStorage.token) {
  $('token').value = sessionStorage.token;
  login(false);
}
