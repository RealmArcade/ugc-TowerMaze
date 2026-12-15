#!/usr/bin/env node
'use strict';

// Builds the ability synergy web:
// - gives every unit ability a recipe of 2 or 3 named units (including its own unit)
// - keeps every group symmetric across the same ability slot of its units
// - writes the recipe text into metadata.json tooltips
// - writes the C# recipe tables used by the map script
//
// Run from the project root: node tools/generate_ability_synergy.js
// Use --dry-run to print the result without writing files.

const fs = require('fs');
const path = require('path');

const ROOT = path.resolve(__dirname, '..');
const METADATA_PATH = path.join(ROOT, 'metadata.json');
const CONTENT_PATH = path.join(ROOT, 'MapScript.Content.cs');
const SYNERGY_PATH = path.join(ROOT, 'MapScript.Synergy.g.cs');

const COMMON_ABILITY_IDS = new Set([
  'ability/swap_towers',
  'ability/merge_units',
  'ability/sell_tower',
]);

const RECIPE_MARKER = '\r\n\r\nUnlock recipe: ';

// Ability template names normally match their C# enum member. Tithe is the one old display name.
const ENUM_MEMBER_OVERRIDES = new Map([
  ['ability/creep_flesh_sculptor_tithe', 'Ledger'],
]);

const MAX_VALIDATION_RETRIES = 5000;
const MAX_WEB_ATTEMPTS = 100000;
const DRY_RUN = process.argv.includes('--dry-run');

// Fix wording that referred to a unit by a shortened name before bolding unit names.
const BASE_TEXT_FIXES = [
  ['beside another Shieldwall', 'beside another [b]Grunt Shieldwall[/b]'],
  ['two smaller Rootbinders', 'two smaller [b]Rootbinder[/b] creeps'],
  ['two smaller imps', 'two smaller [b]Imp Swarm[/b] creeps'],
];

class RestartWeb extends Error {}

function fisherYatesShuffle(items) {
  for (let index = items.length - 1; index > 0; index--) {
    const swap = Math.floor(Math.random() * (index + 1));
    const value = items[index];
    items[index] = items[swap];
    items[swap] = value;
  }
  return items;
}

function datasetStats(dataset) {
  const mean = dataset.reduce((sum, value) => sum + value, 0) / dataset.length;
  const variance = dataset.reduce((sum, value) => sum + ((value - mean) ** 2), 0) / dataset.length;
  return { mean, stdDev: Math.sqrt(variance) };
}

function makeSynergyCountDataset(totalAbilities) {
  const twos = Math.round(totalAbilities * 0.7);
  const threes = totalAbilities - twos;
  const dataset = [
    ...Array(twos).fill(2),
    ...Array(threes).fill(3),
  ];
  return fisherYatesShuffle(dataset);
}

function isValidSynergy(cards, referenced) {
  for (const card of cards) {
    const refs = referenced.get(card.slug);
    for (const other of cards) {
      if (other.slug !== card.slug && refs.has(other.slug))
        return false;
    }
  }
  return true;
}

function tryBuildWeb(units, totalAbilities) {
  const dataset = makeSynergyCountDataset(totalAbilities);
  const referenced = new Map(units.map(unit => [unit.slug, new Set()]));
  const groups = [];
  let datasetIndex = 0;

  for (let abilityIdx = 1; abilityIdx <= 3; abilityIdx++) {
    const deck = [];
    for (const unit of units) {
      const abilityId = unit.abilities[abilityIdx - 1];
      if (abilityId)
        deck.push({ slug: unit.slug, name: unit.name, order: unit.order, abilityId, abilityIdx });
    }

    if (deck.length === 0)
      continue;

    fisherYatesShuffle(deck);

    while (deck.length > 0) {
      if (datasetIndex >= dataset.length)
        throw new RestartWeb('ability_synergy_count dataset exhausted');
      if (deck.length === 1)
        throw new RestartWeb('one card left at ability slot ' + abilityIdx);

      const count = dataset[datasetIndex];
      if (deck.length < count)
        throw new RestartWeb('final draw needs ' + count + ' cards but ' + deck.length + ' remain at ability slot ' + abilityIdx);

      let drawn = null;
      let retries = 0;
      while (drawn === null) {
        const cards = deck.splice(deck.length - count, count);
        if (abilityIdx === 1 || isValidSynergy(cards, referenced)) {
          drawn = cards;
          break;
        }

        deck.push(...cards);
        fisherYatesShuffle(deck);
        retries++;
        if (retries > MAX_VALIDATION_RETRIES)
          throw new RestartWeb('synergy validation failed at ability slot ' + abilityIdx);
      }

      for (const card of drawn) {
        const refs = referenced.get(card.slug);
        for (const other of drawn) {
          if (other.slug !== card.slug)
            refs.add(other.slug);
        }
      }

      drawn.sort((a, b) => a.order - b.order);
      groups.push({ abilityIdx, cards: drawn });
      datasetIndex++;
    }
  }

  return { groups, datasetUsed: datasetIndex, datasetSize: dataset.length };
}

function buildWeb(units, totalAbilities) {
  for (let attempt = 1; attempt <= MAX_WEB_ATTEMPTS; attempt++) {
    try {
      const result = tryBuildWeb(units, totalAbilities);
      result.attempts = attempt;
      return result;
    } catch (error) {
      if (error instanceof RestartWeb)
        continue;
      throw error;
    }
  }

  throw new Error('Could not build a valid synergy web after ' + MAX_WEB_ATTEMPTS + ' attempts');
}

function collectUnits(metadata) {
  const abilityTemplates = new Map(metadata.Templates.Abilities.map(ability => [ability.TemplateID, ability]));
  const soldierTemplates = metadata.Templates.Units.filter(unit =>
    typeof unit.TemplateID === 'string' && unit.TemplateID.startsWith('unit/creep_'));

  const units = soldierTemplates.map((unit, order) => {
    const slug = unit.TemplateID.slice('unit/creep_'.length);
    const abilityIds = (unit.Abilities || []).filter(id => !COMMON_ABILITY_IDS.has(id));
    if (abilityIds.length < 1 || abilityIds.length > 3)
      throw new Error('Unit ' + unit.Name + ' has ' + abilityIds.length + ' unit abilities; expected 1 to 3');
    for (const abilityId of abilityIds) {
      if (!abilityTemplates.has(abilityId))
        throw new Error('Unit ' + unit.Name + ' references missing ability ' + abilityId);
    }
    return { slug, name: unit.Name, order, abilities: abilityIds };
  });

  const seenAbilities = new Map();
  for (const unit of units) {
    for (const abilityId of unit.abilities) {
      if (seenAbilities.has(abilityId))
        throw new Error('Ability ' + abilityId + ' is assigned to more than one unit');
      seenAbilities.set(abilityId, unit);
    }
  }

  return { units, abilityTemplates };
}

function escapeRegExp(text) {
  return text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
}

function stripRecipe(text) {
  const markerIndex = text.indexOf(RECIPE_MARKER);
  return markerIndex >= 0 ? text.slice(0, markerIndex) : text;
}

function applyBaseTextFixes(text) {
  let result = text;
  for (const [search, replacement] of BASE_TEXT_FIXES)
    result = result.split(search).join(replacement);
  return result;
}

function boldUnitNames(text, namesLongestFirst) {
  const parts = text.split(/(\[b\][\s\S]*?\[\/b\])/);
  return parts.map((part, index) => {
    if (index % 2 === 1)
      return part;

    let result = part;
    for (const name of namesLongestFirst) {
      result = result.replace(new RegExp('\\b' + escapeRegExp(name) + '\\b', 'g'), '[b]' + name + '[/b]');
    }
    return result;
  }).join('');
}

function parseEnumValues(source, enumName) {
  const match = source.match(new RegExp('enum\\s+' + enumName + '\\s*\\{([^}]*)\\}'));
  if (!match)
    throw new Error('Could not find enum ' + enumName + ' in MapScript.Content.cs');
  return new Set(match[1].split(',').map(value => value.trim()).filter(Boolean));
}

function parseAbilityTemplateKey(ability) {
  const match = /^\{\{Strings\.([A-Za-z0-9_]+)\}\}$/.exec((ability.Description || '').trim());
  if (!match)
    throw new Error('Ability ' + ability.TemplateID + ' does not reference one Strings key');
  return match[1];
}

function updateMetadataText(metadata, units, abilityTemplates, recipes) {
  const unitBySlug = new Map(units.map(unit => [unit.slug, unit]));
  const namesLongestFirst = [...new Set(units.map(unit => unit.name))]
    .sort((a, b) => b.length - a.length);
  const usedKeys = new Set();

  for (const unit of units) {
    for (const abilityId of unit.abilities) {
      const ability = abilityTemplates.get(abilityId);
      const key = parseAbilityTemplateKey(ability);
      if (usedKeys.has(key))
        throw new Error('Strings key ' + key + ' is used by more than one unit ability');
      usedKeys.add(key);
      if (typeof metadata.Strings[key] !== 'string')
        throw new Error('Missing Strings entry ' + key);

      const slugs = recipes.get(abilityId);
      let base = stripRecipe(metadata.Strings[key]);
      base = applyBaseTextFixes(base);
      base = boldUnitNames(base, namesLongestFirst);
      const recipeText = slugs
        .map(slug => '[b]' + unitBySlug.get(slug).name + '[/b]')
        .join(' + ');
      metadata.Strings[key] = base + RECIPE_MARKER + recipeText;
    }
  }

  return usedKeys;
}

function buildSynergyCSharp(metadata, units, abilityTemplates, recipes, contentSource) {
  const creepPassives = parseEnumValues(contentSource, 'CreepPassive');
  const towerAbilities = parseEnumValues(contentSource, 'TowerAbility');
  const unitBySlug = new Map(units.map(unit => [unit.slug, unit]));
  const passiveLines = [];
  const abilityLines = [];
  const passiveIdLines = [];
  const abilityIdLines = [];
  const passiveNameLines = [];
  const abilityNameLines = [];
  const seenMembers = new Set();

  for (const unit of units) {
    for (const abilityId of unit.abilities) {
      const ability = abilityTemplates.get(abilityId);
      const member = ENUM_MEMBER_OVERRIDES.get(abilityId)
        || ability.Name.replace(/[^A-Za-z0-9]/g, '');
      if (creepPassives.has(member) && towerAbilities.has(member))
        throw new Error('Ability enum member ' + member + ' exists in both CreepPassive and TowerAbility');
      const isPassive = creepPassives.has(member);
      const enumName = isPassive ? 'CreepPassive' : 'TowerAbility';
      const enumValues = isPassive ? creepPassives : towerAbilities;
      if (!enumValues.has(member))
        throw new Error('Ability ' + abilityId + ' maps to missing enum ' + enumName + '.' + member);
      if (seenMembers.has(enumName + '.' + member))
        throw new Error('Enum ' + enumName + '.' + member + ' is used by more than one ability');

      seenMembers.add(enumName + '.' + member);
      const slugs = recipes.get(abilityId).map(slug => slug);
      if (slugs.some(slug => !unitBySlug.has(slug)))
        throw new Error('Recipe for ' + abilityId + ' references an unknown unit');
      const line = '        [' + enumName + '.' + member + '] = new[] { '
        + slugs.map(slug => JSON.stringify(slug)).join(', ') + ' },';
      const idLine = '        [' + enumName + '.' + member + '] = ' + JSON.stringify(abilityId) + ',';
      const nameLine = '        [' + enumName + '.' + member + '] = ' + JSON.stringify(ability.Name) + ',';
      if (isPassive) {
        passiveLines.push(line);
        passiveIdLines.push(idLine);
        passiveNameLines.push(nameLine);
      } else {
        abilityLines.push(line);
        abilityIdLines.push(idLine);
        abilityNameLines.push(nameLine);
      }
    }
  }

  if (passiveLines.length !== creepPassives.size - 1)
    throw new Error('Expected one passive recipe per CreepPassive, got ' + passiveLines.length);
  if (abilityLines.length !== towerAbilities.size - 1)
    throw new Error('Expected one tower recipe per TowerAbility, got ' + abilityLines.length);

  return [
    '// <auto-generated />',
    '// Generated by tools/generate_ability_synergy.js. Re-run that script to rebuild the synergy web.',
    'using System.Collections.Generic;',
    '',
    'namespace Realm.Maps;',
    '',
    'public static class AbilitySynergy',
    '{',
    '    public static readonly Dictionary<CreepPassive, string[]> Passives = new()',
    '    {',
    ...passiveLines,
    '    };',
    '',
    '    public static readonly Dictionary<TowerAbility, string[]> Abilities = new()',
    '    {',
    ...abilityLines,
    '    };',
    '',
    '    public static readonly Dictionary<CreepPassive, string> PassiveAbilityIds = new()',
    '    {',
    ...passiveIdLines,
    '    };',
    '',
    '    public static readonly Dictionary<TowerAbility, string> TowerAbilityIds = new()',
    '    {',
    ...abilityIdLines,
    '    };',
    '',
    '    public static readonly Dictionary<CreepPassive, string> PassiveAbilityNames = new()',
    '    {',
    ...passiveNameLines,
    '    };',
    '',
    '    public static readonly Dictionary<TowerAbility, string> TowerAbilityNames = new()',
    '    {',
    ...abilityNameLines,
    '    };',
    '}',
    '',
  ].join('\n');
}

function serializeMetadata(metadata, rawMetadata) {
  const newline = rawMetadata.includes('\r\n') ? '\r\n' : '\n';
  let output = JSON.stringify(metadata, null, 2);

  // Keep the original number spelling for FlowDirectionY instead of JavaScript's lowercase e-8 form.
  const flowValues = [...rawMetadata.matchAll(/"FlowDirectionY":\s*([^,\r\n]+)/g)]
    .map(match => match[1]);
  let flowIndex = 0;
  output = output.replace(/"FlowDirectionY":\s*[^,\r\n]+/g, match => {
    const original = flowValues[flowIndex++];
    if (original === undefined)
      return match;
    const separator = match.indexOf(':');
    return match.slice(0, separator + 1) + ' ' + original;
  });

  if (newline === '\r\n')
    output = output.replace(/\r?\n/g, '\r\n');
  if (rawMetadata.endsWith('\n'))
    output += newline;
  return output;
}

function main() {
  const rawMetadata = fs.readFileSync(METADATA_PATH, 'utf8');
  const metadata = JSON.parse(rawMetadata);
  const contentSource = fs.readFileSync(CONTENT_PATH, 'utf8');
  const { units, abilityTemplates } = collectUnits(metadata);
  const totalAbilities = units.reduce((sum, unit) => sum + unit.abilities.length, 0);

  const probeDataset = makeSynergyCountDataset(totalAbilities);
  const stats = datasetStats(probeDataset);

  const web = buildWeb(units, totalAbilities);

  const recipes = new Map();
  for (const group of web.groups) {
    const slugs = group.cards.map(card => card.slug);
    for (const card of group.cards) {
      if (recipes.has(card.abilityId))
        throw new Error('Ability ' + card.abilityId + ' was placed in more than one synergy');
      recipes.set(card.abilityId, slugs);
    }
  }
  if (recipes.size !== totalAbilities)
    throw new Error('Expected ' + totalAbilities + ' ability recipes, got ' + recipes.size);

  updateMetadataText(metadata, units, abilityTemplates, recipes);
  const csharp = buildSynergyCSharp(metadata, units, abilityTemplates, recipes, contentSource);

  if (!DRY_RUN) {
    fs.writeFileSync(METADATA_PATH, serializeMetadata(metadata, rawMetadata), 'utf8');
    fs.writeFileSync(SYNERGY_PATH, csharp, 'utf8');
  }

  const unitBySlug = new Map(units.map(unit => [unit.slug, unit]));
  const sizeCounts = { 2: 0, 3: 0 };
  for (const group of web.groups)
    sizeCounts[group.cards.length]++;

  console.log('Total unit abilities: ' + totalAbilities);
  console.log('Dataset: ' + totalAbilities + ' entries, mean ' + stats.mean.toFixed(3)
    + ', population std ' + stats.stdDev.toFixed(4)
    + ' (' + probeDataset.filter(value => value === 2).length + 'x2, '
    + probeDataset.filter(value => value === 3).length + 'x3)');
  console.log('Web built after ' + web.attempts + ' attempt(s): ' + web.groups.length + ' groups ('
    + sizeCounts[2] + ' pairs, ' + sizeCounts[3] + ' triples), '
    + web.datasetUsed + '/' + web.datasetSize + ' dataset entries used');
  for (const group of web.groups) {
    const abilityOf = new Map();
    for (const unit of units) {
      for (let index = 0; index < unit.abilities.length; index++) {
        const ability = abilityTemplates.get(unit.abilities[index]);
        abilityOf.set(unit.slug + ':' + (index + 1), ability.Name);
      }
    }
    console.log('  Slot ' + group.abilityIdx + ': ' + group.cards
      .map(card => unitBySlug.get(card.slug).name + ' / ' + abilityOf.get(card.slug + ':' + group.abilityIdx))
      .join('  +  '));
  }
  console.log(DRY_RUN ? 'Dry run: no files written.' : 'Wrote metadata.json and MapScript.Synergy.g.cs.');
}

main();
