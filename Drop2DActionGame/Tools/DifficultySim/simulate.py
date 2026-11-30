#!/usr/bin/env python3
"""難易度シミュレータ(サバイバルの 1 プレイを何百回も試し、難しさを数字で見る)

ゲームと同じ Assets/Settings/Resources/Difficulty.json を読み、プレハブとスクリプトから
プレイヤー・敵・アイテム・レベルアップの値を取り出して、腕前の違うプレイヤー(model.json の profiles)ごとに
結果(倒れる割合・クリアの割合・レベル・主との戦い)を出す。targets.json の目標と比べて、合っているかも出す。

使い方(Drop2DActionGame フォルダで):
    python Tools/DifficultySim/simulate.py                       # 全員を 400 回ずつ
    python Tools/DifficultySim/simulate.py --runs 1000 --seed 3
    python Tools/DifficultySim/simulate.py --profile average --set scaling.hpPerMinute=0.3
    python Tools/DifficultySim/simulate.py --json result.json    # 機械が読む形でも書き出す

外部のライブラリは使わない(標準の Python 3.8 以上)。乱数の種を同じにすれば、同じ結果になる。
"""
import argparse
import copy
import json
import math
import os
import random
import re
import statistics
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.normpath(os.path.join(HERE, '..', '..'))
ASSETS = os.path.join(PROJECT, 'Assets')
CONFIG_PATH = os.path.join(ASSETS, 'Settings', 'Resources', 'Difficulty.json')

STATS = ['MaxHP', 'Attack', 'Defense', 'MoveSpeed', 'JumpPower', 'DropKickSpeed', 'Luck', 'DropRate', 'PickupRange']
RARITY = ['Common', 'Uncommon', 'Rare', 'Epic', 'Legendary']

# 難易度の設定の id とチームの敵のプレハブ(ProductBuilder の対応と同じ)
ENEMY_PREFABS = {
    'Patroller': 'Prefabs/Enemies/Enemy_Patroller.prefab',
    'Splitter': 'Prefabs/Enemies/Enemy_Splitter.prefab',
    'Charger': 'Prefabs/Enemies/Enemy_Charger.prefab',
    'Shooter': 'Prefabs/Enemies/Enemy_Shooter.prefab',
    'Spiker': 'Prefabs/Enemies/Enemy_Spiker.prefab',
    'Taunter': 'Prefabs/Enemies/Enemy_Taunter.prefab',
    'Guard': 'Prefabs/Enemies/Enemy_Guard.prefab',
    'Teleporter': 'Prefabs/Enemies/Enemy_Teleporter.prefab',
    'QLearner': 'Prefabs/Enemies/Enemy_QLearner.prefab',
    'Online': 'Prefabs/Enemies/Enemy_Online.prefab',
    'Cheater': 'Prefabs/Enemies/Enemy_Cheater.prefab',
    'MLAgent': 'Prefabs/Survival/Enemy_MLAgent.prefab',
}


# ---------------------------------------------------------------- 読み込み

def read(path):
    with open(path, encoding='utf-8') as f:
        return f.read()


def load_json(path):
    with open(path, encoding='utf-8') as f:
        return json.load(f)


def csharp_defaults(path, names):
    """C# の `[SerializeField] private float name = 1.5f;` から既定値を取り出す"""
    text = read(path)
    out = {}
    for name in names:
        m = re.search(r'\b' + name + r'\s*=\s*(-?[0-9.]+)f?\s*;', text)
        if m:
            out[name] = float(m.group(1))
    return out


def prefab_docs(path):
    """Unity の YAML を、(種類, 本文) の一覧にする"""
    text = read(path)
    docs = []
    for part in re.split(r'^--- ', text, flags=re.M)[1:]:
        head, _, body = part.partition('\n')
        docs.append((head, body))
    return docs


def script_guids():
    """スクリプトの GUID とクラス名(ファイル名)の対応"""
    out = {}
    for d, _, files in os.walk(os.path.join(ASSETS, 'Scripts')):
        for f in files:
            if f.endswith('.cs.meta'):
                m = re.search(r'^guid: (\w+)', read(os.path.join(d, f)), re.M)
                if m:
                    out[m.group(1)] = f[:-8]
    return out


GUIDS = None


def components(path):
    """プレハブの MonoBehaviour を (クラス名, {フィールド: 値の文字列}) の一覧にする"""
    global GUIDS
    if GUIDS is None:
        GUIDS = script_guids()
    out = []
    for head, body in prefab_docs(path):
        if '!u!114' not in head:
            continue
        m = re.search(r'm_Script: \{fileID: \d+, guid: (\w+)', body)
        name = GUIDS.get(m.group(1), '?') if m else '?'
        fields = {}
        for fm in re.finditer(r'^  (\w+): ([^\n]*)$', body, re.M):
            fields[fm.group(1)] = fm.group(2).strip()
        out.append((name, fields, body))
    return out


def stats_of(path, defaults):
    s = dict(defaults)
    for name, fields, _ in components(path):
        if name == 'Stats':
            for k in ('maxHP', 'attack', 'defense', 'moveSpeed', 'jumpPower', 'dropKickSpeed', 'luck', 'dropRate', 'pickupRange', 'invincibleAfterHit'):
                if k in fields:
                    s[k] = float(fields[k])
    return s


def load_game():
    """プレハブとスクリプトから、シミュレーションに要る値を集める"""
    scripts = os.path.join(ASSETS, 'Scripts')
    stat_names = ['maxHP', 'attack', 'defense', 'moveSpeed', 'jumpPower', 'dropKickSpeed', 'luck', 'dropRate', 'pickupRange', 'invincibleAfterHit']
    stat_defaults = csharp_defaults(os.path.join(scripts, 'Stats.cs'), stat_names)
    # 初期値を書いていない項目は 0(C# の既定)
    for name in stat_names:
        stat_defaults.setdefault(name, 0.0)
    game = {}
    game['player'] = stats_of(os.path.join(ASSETS, 'Prefabs', 'Player.prefab'), stat_defaults)
    exp = csharp_defaults(os.path.join(scripts, 'Experience', 'PlayerExperience.cs'), ['baseRequired', 'requiredPerLevel'])
    for name, fields, _ in components(os.path.join(ASSETS, 'Prefabs', 'Player.prefab')):
        if name == 'PlayerExperience':
            for k in ('baseRequired', 'requiredPerLevel'):
                if k in fields:
                    exp[k] = float(fields[k])
    game['experience'] = exp

    # 敵の基本の強さ(プレハブの Stats)
    enemies = {}
    for eid, rel in ENEMY_PREFABS.items():
        path = os.path.join(ASSETS, *rel.split('/'))
        if not os.path.exists(path):
            path = os.path.join(ASSETS, 'Prefabs', 'Enemies', 'Enemy_Charger.prefab')
        enemies[eid] = stats_of(path, stat_defaults)
    game['enemies'] = enemies

    # レベルアップの選択肢(LevelUpMenu の既定)
    text = read(os.path.join(scripts, 'Experience', 'LevelUpMenu.cs'))
    ups = []
    for m in re.finditer(r'new Upgrade \{([^}]*)\}', text):
        body = m.group(1)
        stat = re.search(r'stat = StatType\.(\w+)', body).group(1)
        kind = re.search(r'kind = ModifierKind\.(\w+)', body).group(1)
        vals = {k: float(re.search(k + r' = (-?[0-9.]+)f', body).group(1)) for k in ('min', 'max', 'step')}
        ups.append({'stat': stat, 'kind': kind, 'heal': 'healByValue = true' in body, **vals})
    game['upgrades'] = ups
    game['choices'] = csharp_defaults(os.path.join(scripts, 'Experience', 'LevelUpMenu.cs'), ['choiceCount']).get('choiceCount', 3)

    # レア度の出やすさと倍率
    text = read(os.path.join(scripts, 'Items', 'ItemRarity.cs'))
    game['rarityWeights'] = [float(x) for x in re.search(r'baseWeights = \{([^}]*)\}', text).group(1).replace('f', '').split(',')]
    game['rarityMultipliers'] = [float(x) for x in re.search(r'multipliers = \{([^}]*)\}', text).group(1).replace('f', '').split(',')]
    game['items'] = load_items()
    return game


def load_items():
    """アイテムのプレハブから効果を読む(見本と、レア度のないものは除く。ゲームの落とす一覧と同じ)"""
    items = []
    root = os.path.join(ASSETS, 'Prefabs', 'Items')
    passive_defaults = {}
    for d, _, files in os.walk(root):
        if os.sep + 'Samples' in d:
            continue
        for f in sorted(files):
            if not f.endswith('.prefab'):
                continue
            comps = components(os.path.join(d, f))
            names = [c[0] for c in comps]
            if 'ItemRarityAura' not in names:
                continue
            item = {'name': f[:-7], 'boosts': [], 'heal': 0.0, 'invincible': 0.0, 'passive': None}
            for name, fields, body in comps:
                if name == 'StatBoostPickup':
                    for bm in re.finditer(r'- stat: (\d+)\s+kind: (\d+)\s+value: ([-0-9.e]+)\s+duration: ([-0-9.e]+)', body):
                        item['boosts'].append({'stat': STATS[int(bm.group(1))], 'kind': 'Add' if bm.group(2) == '0' else 'Multiply',
                                               'value': float(bm.group(3)), 'duration': float(bm.group(4))})
                    item['heal'] = float(fields.get('heal', 0))
                    item['invincible'] = float(fields.get('invincibleSeconds', 0))
                elif name == 'JumpUpPickup':
                    item['boosts'].append({'stat': 'JumpPower', 'kind': 'Multiply', 'value': float(fields.get('value', 1.5)), 'duration': float(fields.get('duration', 5))})
                elif name == 'HealthPotionPickup':
                    if name not in passive_defaults:
                        passive_defaults[name] = csharp_defaults(os.path.join(ASSETS, 'Scripts', 'Items', 'HealthPotionPickup.cs'), ['healAmount'])
                    item['heal'] = float(fields.get('healAmount', passive_defaults[name].get('healAmount', 3)))
                elif name.endswith('Effect') and name not in ('PassiveEffect', 'EnemyDeathEffect'):
                    params = {k: float(v) for k, v in fields.items() if re.fullmatch(r'-?[0-9.]+', v)}
                    item['passive'] = {'kind': name, **params}
            items.append(item)
    return items


# ---------------------------------------------------------------- 設定の上書き

def apply_override(config, expr):
    """--set a.b.c=値。enemies.Charger.hp のように、配列の要素は id でも番号でも指せる"""
    path, _, raw = expr.partition('=')
    try:
        value = json.loads(raw)
    except json.JSONDecodeError:
        value = raw
    keys = path.split('.')
    node = config
    for i, key in enumerate(keys):
        last = i == len(keys) - 1
        if isinstance(node, list):
            if key.isdigit():
                idx = int(key)
            else:
                idx = next((j for j, e in enumerate(node) if isinstance(e, dict) and e.get('id') == key), None)
                if idx is None:
                    raise SystemExit(f'--set: {key} が見つかりません ({expr})')
            if last:
                node[idx] = value
            else:
                node = node[idx]
        else:
            if key not in node and not last:
                raise SystemExit(f'--set: {key} が見つかりません ({expr})')
            if last:
                node[key] = value
            else:
                node = node[key]


# ---------------------------------------------------------------- 1 回のプレイ

class Run:
    def __init__(self, game, config, model, profile, rng):
        self.g, self.c, self.m, self.p, self.rng = game, config, model, profile, rng
        pl = game['player']
        self.base = {'MaxHP': pl['maxHP'], 'Attack': pl['attack'], 'Defense': pl['defense'], 'MoveSpeed': pl['moveSpeed'],
                     'JumpPower': pl['jumpPower'], 'DropKickSpeed': pl['dropKickSpeed'], 'Luck': pl['luck'], 'DropRate': pl['dropRate'],
                     'PickupRange': pl['pickupRange']}
        self.adds = {k: 0.0 for k in STATS}
        self.mults = {k: 1.0 for k in STATS}
        self.temps = []  # (残り秒, stat, kind, value)
        self.hp = self.stat('MaxHP')
        self.iframe_base = pl.get('invincibleAfterHit', 0.2)
        self.level, self.exp = 1, 0.0
        self.passives = {}
        self.t = 0.0
        self.enemies = []
        self.kills = 0
        self.spawn_timer = 0.0
        self.damage_taken = 0.0
        self.bosses = []  # 倒した主の (分, かかった秒)
        self.boss_lost = False
        self.invuln = 0.0
        self.temp_invuln = 0.0
        self.stage_items = model.get('stageItems', 10)
        self.timeline = {}
        self.final = None
        self.outcome = None
        self.death_minute = None

    # ----- ステータス(Stats と同じ: (基礎 + 加算) × 乗算)
    def stat(self, s):
        add = self.adds[s] + sum(v for (_, st, k, v) in self.temps if st == s and k == 'Add')
        mul = self.mults[s]
        for (_, st, k, v) in self.temps:
            if st == s and k == 'Multiply':
                mul *= v
        return (self.base[s] + add) * mul

    def add_mod(self, s, kind, value, duration=0.0):
        if duration > 0:
            self.temps.append([duration, s, kind, value])
        elif kind == 'Add':
            self.adds[s] += value
        else:
            self.mults[s] *= value

    def heal(self, amount):
        self.hp = min(self.stat('MaxHP'), self.hp + amount)

    # ----- 経験値とレベルアップ(PlayerExperience / LevelUpMenu と同じ)
    def required(self):
        e = self.g['experience']
        return e.get('baseRequired', 5) + e.get('requiredPerLevel', 3) * (self.level - 1)

    def gain_exp(self, amount):
        self.exp += amount * self.m.get('orbPickup', 0.95)
        while self.exp >= self.required():
            self.exp -= self.required()
            self.level += 1
            self.level_up()

    def level_up(self):
        ups = self.g['upgrades']
        offered = self.rng.sample(range(len(ups)), min(int(self.g['choices']), len(ups)))
        prio = self.p.get('upgradePriority', STATS)
        offered.sort(key=lambda i: prio.index(ups[i]['stat']) if ups[i]['stat'] in prio else 99)
        u = ups[offered[0]]
        steps = int((u['max'] - u['min']) / u['step'] + 0.0001) if u['step'] > 0 else 0
        value = u['min'] + u['step'] * min(steps, int(self.rng.random() * (steps + 1))) if u['step'] > 0 else self.rng.uniform(u['min'], u['max'])
        self.add_mod(u['stat'], u['kind'], value)
        if u['heal']:
            self.heal(value)

    # ----- アイテム(ItemRarityTable / StatBoostPickup / PassivePickup と同じ考え方)
    def roll_rarity(self, minimum=0):
        growth = 1 + max(0.0, self.stat('Luck'))
        weights = [w * growth ** i for i, w in enumerate(self.g['rarityWeights'])]
        r = self.rng.random() * sum(weights)
        idx = 0
        for i, w in enumerate(weights):
            r -= w
            if r < 0:
                idx = i
                break
        return max(idx, minimum)

    def pick_item(self):
        items = self.g['items']
        weights = [self.item_weight(it['name']) for it in items]
        total = sum(weights)
        if total <= 0:
            return None
        r = self.rng.random() * total
        for it, w in zip(items, weights):
            r -= w
            if r < 0:
                return it
        return items[-1]

    def item_weight(self, name):
        for w in self.c.get('drops', {}).get('itemWeights', []):
            if w.get('prefab') == name:
                return float(w.get('weight', 1))
        return 1.0

    def take_item(self, item, rarity):
        m = self.g['rarityMultipliers'][rarity]
        for b in item['boosts']:
            value = b['value'] * m if b['kind'] == 'Add' else max(0.0, 1 + (b['value'] - 1) * m)
            self.add_mod(b['stat'], b['kind'], value, b['duration'])
        if item['heal'] > 0:
            self.heal(item['heal'] * m)
        if item['invincible'] > 0:
            self.temp_invuln = max(self.temp_invuln, item['invincible'] * m)
        if item['passive']:
            kind = item['passive']['kind']
            cur = self.passives.get(kind)
            cap = item['passive'].get('maxLevel', 5)
            if cur is None:
                self.passives[kind] = {'level': min(m, cap), **item['passive']}
            else:
                cur['level'] = min(cap, cur['level'] + m)
        self.hp = min(self.hp, self.stat('MaxHP'))

    def plevel(self, kind):
        p = self.passives.get(kind)
        return p['level'] if p else 0.0

    # ----- 敵
    def spawn_enemy(self, eid, minute):
        tuning = next((e for e in self.c.get('enemies', []) if e.get('id') == eid), {})
        base = self.g['enemies'][eid]
        s = self.c['scaling']
        hp = base['maxHP'] * tuning.get('hp', 1) * (1 + s['hpPerMinute'] * minute)
        atk = (base['attack'] + s['attackPerMinute'] * minute) * tuning.get('attack', 1)
        dfn = base['defense'] + s['defensePerMinute'] * minute
        spd = base['moveSpeed'] * tuning.get('speed', 1) * min(1 + s['speedPerMinute'] * minute, max(1, s['maxSpeedMultiplier']))
        beh = self.m['enemyBehavior'].get(eid, {})
        approach = self.m.get('approachSeconds', 6) * 2.0 / max(0.5, spd)
        engages = self.rng.random() < beh.get('engage', 1.0)
        self.enemies.append({'id': eid, 'hp': hp, 'atk': atk, 'def': dfn, 'arrive': self.t + approach, 'engage': engages,
                             'exp': tuning.get('exp', 1) * (1 + s['expPerMinute'] * minute), 'gen': 0})

    def alive_count(self, eid=None):
        return sum(1 for e in self.enemies if eid is None or e['id'] == eid)

    def spawn_step(self, dt):
        c = self.c
        minute = self.t / 60
        if self.t < c.get('startDelaySeconds', 6):
            return
        phase = None
        for ph in c.get('phases', []):
            if ph['fromMinute'] <= minute:
                phase = ph
        if not phase or not phase.get('spawn'):
            return
        self.spawn_timer += dt
        if self.spawn_timer < max(0.1, phase['interval']):
            return
        self.spawn_timer = 0.0
        for _side in (-1, 1):
            count = self.rng.randint(phase['minCount'], max(phase['minCount'], phase['maxCount']))
            for _ in range(count):
                if self.alive_count() >= c.get('maxAlive', 60):
                    return
                eid = self.pick_enemy(phase)
                if eid is None:
                    break
                self.spawn_enemy(eid, minute)

    def pick_enemy(self, phase):
        choices = []
        for w in phase['spawn']:
            eid = w['id']
            if w.get('weight', 0) <= 0 or eid not in self.g['enemies']:
                continue
            tuning = next((e for e in self.c.get('enemies', []) if e.get('id') == eid), {})
            cap = tuning.get('maxAlive', 0)
            if cap and self.alive_count(eid) >= cap:
                continue
            choices.append((eid, w['weight']))
        total = sum(w for _, w in choices)
        if total <= 0:
            return None
        r = self.rng.random() * total
        for eid, w in choices:
            r -= w
            if r < 0:
                return eid
        return choices[-1][0]

    def kill(self, e):
        self.enemies.remove(e)
        self.kills += 1
        self.gain_exp(e['exp'])
        self.heal(0.5 * self.plevel('VampireFangEffect'))
        if self.plevel('GoldenChikuwaEffect'):
            self.add_mod('Attack', 'Add', self.passives['GoldenChikuwaEffect'].get('attackPerKill', 0.1) * self.plevel('GoldenChikuwaEffect'))
        chance = min(1.0, self.c.get('drops', {}).get('chance', 0.25) * (1 + self.stat('DropRate')))
        if self.rng.random() < chance:
            item = self.pick_item()
            if item:
                self.take_item(item, self.roll_rarity())
        # 分裂型: 倒すと HP が 1 少ない 2 体に分かれる(最大 2 回)
        if e['id'] == 'Splitter' and e['gen'] < 2:
            base = self.g['enemies']['Splitter']
            for _ in range(2):
                self.enemies.append({'id': 'Splitter', 'hp': max(1.0, base['maxHP'] - (e['gen'] + 1)), 'atk': base['attack'], 'def': base['defense'],
                                     'arrive': self.t, 'engage': True, 'exp': e['exp'], 'gen': e['gen'] + 1})

    # ----- 1 歩(dt 秒)
    def step(self, dt):
        self.t += dt
        for tmp in self.temps:
            tmp[0] -= dt
        self.temps = [tmp for tmp in self.temps if tmp[0] > 0]
        self.temp_invuln = max(0.0, self.temp_invuln - dt)
        self.spawn_step(dt)

        # 洞窟に置かれたアイテムを、ときどき見つける
        if self.stage_items > 0 and self.rng.random() < self.p.get('explore', 0.5) * self.m.get('stageItemFindPerMinute', 0.8) * dt / 60:
            self.stage_items -= 1
            item = self.pick_item()
            if item:
                self.take_item(item, self.roll_rarity())

        engaged = [e for e in self.enemies if e['engage'] and e['arrive'] <= self.t][:int(self.m.get('engageCap', 8))]
        atk = self.stat('Attack')

        # 攻める: 落下蹴り(速いほど多く蹴れる)、雷、回る蹴り玉
        kicks = self.p['kicksPerSecond'] * math.sqrt(max(0.3, self.stat('DropKickSpeed') / 18.0)) * dt
        while kicks > 0 and engaged:
            if kicks < 1 and self.rng.random() > kicks:
                break
            kicks -= 1
            e = engaged[0] if self.rng.random() < 0.7 else self.rng.choice(engaged)
            dodge = self.m['enemyBehavior'].get(e['id'], {}).get('dodge', 0)
            if self.rng.random() < self.p['hitChance'] * (1 - dodge):
                e['hp'] -= max(1.0, atk - e['def'])
                if e['hp'] <= 0:
                    engaged.remove(e)
                    self.kill(e)
        lv = self.plevel('LightningEffect')
        if lv and engaged:
            strikes = int(lv) * dt / self.passives['LightningEffect'].get('interval', 3)
            for _ in range(int(strikes) + (1 if self.rng.random() < strikes % 1 else 0)):
                if not engaged:
                    break
                e = self.rng.choice(engaged)
                e['hp'] -= max(1.0, atk * self.passives['LightningEffect'].get('damageRate', 1) - e['def'])
                if e['hp'] <= 0:
                    engaged.remove(e)
                    self.kill(e)
        lv = self.plevel('OrbitKettleEffect')
        if lv and engaged:
            hits = int(lv) * self.m.get('orbitHitsPerSecond', 0.8) * dt
            for _ in range(int(hits) + (1 if self.rng.random() < hits % 1 else 0)):
                if not engaged:
                    break
                e = self.rng.choice(engaged)
                e['hp'] -= max(1.0, atk * self.passives['OrbitKettleEffect'].get('damageRate', 0.5) - e['def'])
                if e['hp'] <= 0:
                    engaged.remove(e)
                    self.kill(e)

        # 守る: 近くの敵が当てようとする。当たると短い無敵(黒帯で長くなる)
        self.invuln = max(0.0, self.invuln - dt)
        charm = self.plevel('CharmEffect')
        iframe = max(self.iframe_base, (2 + 0.5 * (charm - 1)) if charm else 0)
        defense = self.stat('Defense')
        for e in engaged:
            beh = self.m['enemyBehavior'].get(e['id'], {})
            attempts = self.m.get('contactRate', 0.35) * beh.get('threat', 1) * dt
            if self.rng.random() < attempts and self.rng.random() > self.p['evasion']:
                if self.invuln <= 0 and self.temp_invuln <= 0:
                    dmg = max(1.0, e['atk'] - defense)
                    self.hp -= dmg
                    self.damage_taken += dmg
                    self.invuln = iframe + self.m.get('recoverSeconds', 0.3)
        # 自然回復(巻き布)
        lv = self.plevel('RegenEffect')
        if lv:
            self.heal(self.passives['RegenEffect'].get('amount', 1) * dt / (self.passives['RegenEffect'].get('interval', 8) / lv))

    # ----- 主との戦い
    def fight_boss(self, side):
        b = self.c['boss']
        minute = self.t / 60
        hp = b['hp'] * (1 + b['hpPerMinute'] * minute)
        atk = b['attack'] + b['attackPerMinute'] * minute
        dfn = b.get('defense', 0)
        bm = self.m.get('boss', {})
        start = self.t
        dt = 0.25
        phase = 1
        transition = 0.0
        while hp > 0 and self.hp > 0 and self.t < self.c['timeLimitSeconds']:
            self.t += dt
            transition = max(0.0, transition - dt)
            # 3 段階。段階が変わる瞬間は無敵(1.5 秒)
            ratio = hp / (b['hp'] * (1 + b['hpPerMinute'] * minute))
            nxt = 3 if ratio <= 0.33 else 2 if ratio <= 0.66 else 1
            if nxt > phase:
                phase = nxt
                transition = 1.5
            kicks = self.p['kicksPerSecond'] * math.sqrt(max(0.3, self.stat('DropKickSpeed') / 18.0)) * dt
            if transition <= 0 and self.rng.random() < kicks * self.p.get('bossHitChance', 0.45) * (1 - bm.get('dodge', 0.3)):
                hp -= max(1.0, self.stat('Attack') - dfn)
            lv = self.plevel('LightningEffect')
            if lv and transition <= 0 and self.rng.random() < int(lv) * dt / self.passives['LightningEffect'].get('interval', 3):
                hp -= max(1.0, self.stat('Attack') - dfn)
            rate = bm.get('attackRate', 0.55) * (1.0 + 0.25 * (phase - 1)) * dt
            self.invuln = max(0.0, self.invuln - dt)
            if self.rng.random() < rate and self.rng.random() > self.p.get('bossEvasion', 0.5) and self.invuln <= 0:
                dmg = max(1.0, atk - self.stat('Defense'))
                self.hp -= dmg
                self.damage_taken += dmg
                charm = self.plevel('CharmEffect')
                self.invuln = max(self.iframe_base, (2 + 0.5 * (charm - 1)) if charm else 0) + self.m.get('recoverSeconds', 0.3)
            lv = self.plevel('RegenEffect')
            if lv:
                self.heal(self.passives['RegenEffect'].get('amount', 1) * dt / (self.passives['RegenEffect'].get('interval', 8) / lv))
        if hp <= 0:
            self.bosses.append((round(start / 60, 2), round(self.t - start, 1)))
            self.gain_exp(b.get('exp', 50))
            item = self.pick_item()
            if item:
                self.take_item(item, self.roll_rarity(int(b.get('minDropRarity', 3))))
            return True
        if self.hp <= 0:
            self.boss_lost = True
        return False

    def play(self):
        limit = self.c['timeLimitSeconds']
        dt = self.m.get('dt', 0.5)
        plan = list(self.p.get('engageBossAtMinutes', []))
        while self.t < limit:
            if plan and self.t / 60 >= plan[0]:
                plan.pop(0)
                # 主の巣に行く間は、ほかの敵から離れる
                self.enemies = [e for e in self.enemies if not (e['engage'] and e['arrive'] <= self.t)]
                self.fight_boss(len(self.bosses))
                if self.hp <= 0:
                    break
                if len(self.bosses) >= 2:
                    self.outcome = 'victory'
                    break
                continue
            self.step(dt)
            minute = int(self.t // 60)
            if minute not in self.timeline and self.t % 60 < dt:
                self.timeline[minute] = self.snapshot()
            if self.hp <= 0:
                break
        if self.outcome is None:
            if self.hp <= 0:
                self.outcome = 'fallen'
                self.death_minute = self.t / 60
            else:
                self.outcome = 'endured'
        else:
            self.death_minute = None
        self.final = self.snapshot()
        return self

    def snapshot(self):
        return {'level': self.level, 'attack': self.stat('Attack'), 'maxHP': self.stat('MaxHP'), 'hp': self.hp,
                'enemies': len(self.enemies), 'kills': self.kills, 'damage': self.damage_taken}


# ---------------------------------------------------------------- まとめ

def summarize(runs, minutes):
    n = len(runs)
    out = {
        'runs': n,
        'victoryRate': sum(r.outcome == 'victory' for r in runs) / n,
        'enduredRate': sum(r.outcome == 'endured' for r in runs) / n,
        'fallenRate': sum(r.outcome == 'fallen' for r in runs) / n,
    }
    deaths = [r.death_minute for r in runs if r.death_minute is not None]
    out['medianDeathMinute'] = round(statistics.median(deaths), 2) if deaths else None
    fights = [ttk for r in runs for (_, ttk) in r.bosses]
    out['bossTTKSeconds'] = round(statistics.mean(fights), 1) if fights else None
    attempted = [r for r in runs if r.bosses or r.boss_lost]
    out['bossWinRate'] = round(sum(len(r.bosses) for r in attempted) / max(1, sum(len(r.bosses) + (1 if r.boss_lost else 0) for r in attempted)), 3) if attempted else None
    per_minute = []
    for m in range(minutes + 1):
        rows = [r.timeline[m] for r in runs if m in r.timeline]
        if not rows:
            continue
        per_minute.append({'minute': m, 'alive': round(len(rows) / n, 3),
                           **{k: round(statistics.mean(row[k] for row in rows), 2) for k in ('level', 'attack', 'maxHP', 'hp', 'enemies', 'kills', 'damage')}})
    out['perMinute'] = per_minute
    # 終わったとき(倒れた・クリアした・時間切れ)のレベルとステータスの平均
    out['levelAtEnd'] = round(statistics.mean(r.final['level'] for r in runs), 2)
    out['attackAtEnd'] = round(statistics.mean(r.final['attack'] for r in runs), 2)
    out['killsAtEnd'] = round(statistics.mean(r.final['kills'] for r in runs), 1)
    return {k: (round(v, 3) if isinstance(v, float) else v) for k, v in out.items()}


def check_targets(summary, targets):
    results = []
    for metric, (lo, hi) in targets.items():
        value = summary.get(metric)
        ok = value is not None and lo <= value <= hi
        results.append({'metric': metric, 'value': value, 'range': [lo, hi], 'ok': ok})
    return results


def main(argv=None):
    ap = argparse.ArgumentParser(description='Drop の難易度シミュレータ')
    ap.add_argument('--config', default=CONFIG_PATH, help='難易度の設定(既定: ゲームと同じ Difficulty.json)')
    ap.add_argument('--model', default=os.path.join(HERE, 'model.json'), help='プレイヤーの腕前と敵の動きのモデル')
    ap.add_argument('--targets', default=os.path.join(HERE, 'targets.json'), help='目標の範囲')
    ap.add_argument('--runs', type=int, default=400)
    ap.add_argument('--seed', type=int, default=1)
    ap.add_argument('--profile', action='append', help='腕前(novice / average / expert)。何度でも指定できる。既定は全員')
    ap.add_argument('--set', action='append', default=[], help='設定を一時的に上書き(例 scaling.hpPerMinute=0.3)')
    ap.add_argument('--json', help='結果を JSON で書き出すファイル')
    ap.add_argument('--quiet', action='store_true', help='表を出さず、目標の判定だけ出す')
    args = ap.parse_args(argv)

    config = load_json(args.config)
    for expr in args.set:
        apply_override(config, expr)
    model = load_json(args.model)
    targets = load_json(args.targets) if os.path.exists(args.targets) else {}
    game = load_game()
    minutes = int(config['timeLimitSeconds'] // 60)

    report = {'config': os.path.relpath(args.config, PROJECT), 'overrides': args.set, 'seed': args.seed, 'profiles': {}}
    total_ok = total = 0
    for name in args.profile or list(model['profiles']):
        profile = model['profiles'][name]
        rng = random.Random(f'{args.seed}:{name}')
        runs = [Run(game, copy.deepcopy(config), model, profile, random.Random(rng.random())).play() for _ in range(args.runs)]
        summary = summarize(runs, minutes)
        checks = check_targets(summary, targets.get(name, {}))
        total += len(checks)
        total_ok += sum(c['ok'] for c in checks)
        report['profiles'][name] = {'summary': summary, 'targets': checks}

        print(f'== {name}  (runs {args.runs})')
        print(f"   victory {summary['victoryRate']:.0%}  endured {summary['enduredRate']:.0%}  fallen {summary['fallenRate']:.0%}"
              f"  median death {summary['medianDeathMinute']} min  boss TTK {summary['bossTTKSeconds']} s  boss win {summary['bossWinRate']}")
        print(f"   at end: level {summary['levelAtEnd']}  attack {summary['attackAtEnd']}  kills {summary['killsAtEnd']}")
        if not args.quiet:
            print('   min  alive  level  atk   maxHP  hp    enemies  kills  damage')
            for row in summary['perMinute']:
                print(f"   {row['minute']:>3}  {row['alive']:>5.0%}  {row['level']:>5}  {row['attack']:>4}  {row['maxHP']:>5}  {row['hp']:>4}  {row['enemies']:>7}  {row['kills']:>5}  {row['damage']:>6}")
        for c in checks:
            mark = 'OK ' if c['ok'] else 'NG '
            print(f"   {mark} {c['metric']} = {c['value']}  (target {c['range'][0]}..{c['range'][1]})")
    report['score'] = {'passed': total_ok, 'total': total}
    print(f'== targets passed {total_ok}/{total}')
    if args.json:
        with open(args.json, 'w', encoding='utf-8') as f:
            json.dump(report, f, ensure_ascii=False, indent=2)
    return 0 if total_ok == total else 1


if __name__ == '__main__':
    sys.exit(main())
