"""Imports general and skill feats through level 4 from Archives of Nethys. Run from the repo root.

It rewrites Resources/Prototypes/_CF/Character/Feats/General/feats.yml and Resources/Locale/en-US/_CF/feats-general.ftl,
so put fixes here and not in those files.
Only Remaster core books, and no archetype feats. Summaries are the site's one line summaries of ORC licensed rules.
"""
import json
import re
import sys
import urllib.request

SOURCES = ('Player Core', 'Player Core 2', 'GM Core')
OUT = 'Resources/Prototypes/_CF/Character/Feats/General/feats.yml'
LOCALE = 'Resources/Locale/en-US/_CF/feats-general.ftl'
RANKS = {'trained': 'Trained', 'expert': 'Expert', 'master': 'Master', 'legendary': 'Legendary'}
SKILLS = ('Acrobatics', 'Arcana', 'Athletics', 'Crafting', 'Deception', 'Diplomacy', 'Intimidation', 'Lore', 'Medicine',
          'Nature', 'Occultism', 'Performance', 'Religion', 'Society', 'Stealth', 'Survival', 'Thievery')
ACTIONS = {'Single Action': 'Action', 'Two Actions': 'Action', 'Three Actions': 'Action', 'Reaction': 'Reaction', 'Free Action': 'Free'}
# Feats that do something, and the YAML that says what. Everything else is written as pendingAction.
WORKING = {
    'Assured Identification': ['  requiresAnySkill: [Arcana, Nature, Occultism, Religion]', '  requiresRank: Expert', '  grants:', '  - !type:CFGrantOption', '    option: AssuredIdentification'],
    'Quick Identification': ['  requiresAnySkill: [Arcana, Nature, Occultism, Religion]', '  requiresRank: Trained', '  grants:', '  - !type:CFGrantOption', '    option: QuickIdentification'],
    'Charming Liar': ['  grants:', '  - !type:CFGrantOption', '    option: CharmingLiar'],
    'Glad-Hand': ['  grants:', '  - !type:CFGrantOption', '    option: GladHand'],
    'Lie to Me': ['  grants:', '  - !type:CFGrantOption', '    option: LieToMe'],
    'Group Coercion': ['  grants:', '  - !type:CFGrantOption', '    option: GroupCoercion'],
    'Group Impression': ['  grants:', '  - !type:CFGrantOption', '    option: GroupImpression'],
    'Hobnobber': ['  grants:', '  - !type:CFGrantOption', '    option: Hobnobber'],
    'Impressive Performance': ['  grants:', '  - !type:CFGrantOption', '    option: ImpressivePerformance'],
    'Lasting Coercion': ['  grants:', '  - !type:CFGrantOption', '    option: LastingCoercion'],
    'Lengthy Diversion': ['  grants:', '  - !type:CFGrantOption', '    option: LengthyDiversion'],
    'Quick Coercion': ['  grants:', '  - !type:CFGrantOption', '    option: QuickCoercion'],
    'Quick Disguise': ['  grants:', '  - !type:CFGrantOption', '    option: QuickDisguise'],
    'Ride': ['  grants:', '    - !type:CFGrantOption', '      option: Ride'],
    'Steady Balance': ['  grants:', '  - !type:CFGrantBalance'],
    'Underwater Marauder': ['  grants:', '    - !type:CFGrantSwim', '      underwaterMarauder: true'],
    'Magical Shorthand': ['  requiresAnySkill: [Arcana, Nature, Occultism, Religion]', '  requiresRank: Expert',
                          '  grants:', '  - !type:CFGrantOption', '    option: MagicalShorthand'],
    'Battle Medicine': ['  grants:', '  - !type:CFGrantOption', '    option: BattleMedicine'],
    # Checked by id in CFBrewSystem.IsSkilled: they steady mixing outside a cauldron, and add nothing to the feat.
    'Alchemical Crafting': [],
    'Magical Crafting': [],
    'Multilingual': ['  choices:', '  - kind: Language', '    count: 2'],
    'Arcane Sense': ['  grants:', '  - !type:CFGrantSpell', '    spell: DetectMagic'],
    'Armor Proficiency': ['  grants:', '  - !type:CFGrantArmorProficiency'],
    'Canny Acumen': ['  choices:', '  - kind: SaveOrPerception'],
    'Diehard': ['  grants:', '  - !type:CFGrantOption', '    option: Diehard'],
    'Feather Step': ['  grants:', '  - !type:CFGrantIgnoreTerrain', '    featherStep: true'],
    'Fleet': ['  speedBonus: 5'],
    'Hefty Hauler': ['  grants:', '  - !type:CFGrantOption', '    option: HeftyHauler'],
    'Shield Block': ['  grants:', '  - !type:CFGrantOption', '    option: ShieldBlock'],
    'Skill Training': ['  choices:', '  - kind: Skill'],
    'Toughness': ['  grants:', '  - !type:CFGrantHitPoints', '    perLevel: 1', '  - !type:CFGrantOption', '    option: Toughness'],
    'Weapon Proficiency': ['  grants:', '  - !type:CFGrantProficiency', '    proficiencies: [ MartialWeapons ]', '    rank: Trained'],
    # Trip, the jumps and the right-click skill actions, 24 November 2026.
    'Ancestral Paragon': ['  choices:', '  - kind: Feat', '    featSlot: AncestryFeat', '    featLevel: 1'],
    'Bon Mot': ['  grants:', '  - !type:CFGrantAction', '    action: CFActBonMot'],
    'Dirty Trick': ['  grants:', '  - !type:CFGrantAction', '    action: CFActDirtyTrick'],
    'Fascinating Performance': ['  grants:', '  - !type:CFGrantAction', '    action: CFActFascinatingPerformance'],
    'Cat Fall': ['  grants:', '  - !type:CFGrantSafeFall', '    feetLess: 10'],
    'Continual Recovery': ['  grants:', '  - !type:CFGrantOption', '    option: ContinualRecovery'],
    'Natural Medicine': ['  grants:', '  - !type:CFGrantOption', '    option: NaturalMedicine'],
    'Robust Recovery': ['  grants:', '  - !type:CFGrantOption', '    option: RobustRecovery'],
    'Pickpocket': ['  grants:', '  - !type:CFGrantOption', '    option: Pickpocket'],
    'Forager': ['  grants:', '  - !type:CFGrantOption', '    option: Forager'],
    'Quick Jump': ['  grants:', '  - !type:CFGrantOption', '    option: QuickJump'],
    'Powerful Leap': ['  grants:', '  - !type:CFGrantOption', '    option: PowerfulLeap'],
    'Titan Wrestler': ['  grants:', '  - !type:CFGrantOption', '    option: TitanWrestler'],
    'Quick Repair': ['  grants:', '  - !type:CFGrantOption', '    option: QuickRepair'],
    'Quick Squeeze': ['  grants:', '  - !type:CFGrantOption', '    option: QuickSqueeze'],
    'Acrobatic Performer': ['  grants:', '  - !type:CFGrantOption', '    option: AcrobaticPerformer'],
    'Intimidating Glare': ['  grants:', '  - !type:CFGrantOption', '    option: IntimidatingGlare'],
    'Virtuosic Performer': ['  grants:', '  - !type:CFGrantBonus', '    stat: SkillChecks', '    type: Circumstance', '    value: 1', '    skill: Performance'],
    'Pet': ['  grants:', '  - !type:CFGrantPet', '    kind: Familiar'],
    'Student of the Canon': ['  grants:', '  - !type:CFGrantOption', '    option: StudentOfTheCanon'],
    'Untrained Improvisation': ['  grants:', '    - !type:CFGrantImprovisation'],
    # What the most backgrounds give, 28 December 2026.
    'Streetwise': ['  grants:', '  - !type:CFGrantOption', '    option: Streetwise'],
    'Dubious Knowledge': ['  grants:', '  - !type:CFGrantOption', '    option: DubiousKnowledge'],
    'Experienced Professional': ['  grants:', '  - !type:CFGrantOption', '    option: ExperiencedProfessional'],
    "Crafter's Appraisal": ['  grants:', '  - !type:CFGrantOption', '    option: CraftersAppraisal'],
    'Experienced Tracker': ['  grants:', '  - !type:CFGrantOption', '    option: ExperiencedTracker'],
    'Combat Climber': ['  grants:', '  - !type:CFGrantOption', '    option: CombatClimber'],
    'Risky Surgery': ['  grants:', '  - !type:CFGrantOption', '    option: RiskySurgery'],
    'Bargain Hunter': ['  grants:', '  - !type:CFGrantOption', '    option: BargainHunter'],
    'Recognize Spell': ['  requiresAnySkill: [Arcana, Nature, Occultism, Religion]', '  requiresRank: Trained', '  grants:', '  - !type:CFGrantOption', '    option: RecognizeSpell'],
    'Oddity Identification': ['  grants:', '  - !type:CFGrantOption', '    option: OddityIdentification'],
    'Train Animal': ['  grants:', '  - !type:CFGrantOption', '    option: TrainAnimal'],
    'Courtly Graces': ['  grants:', '  - !type:CFGrantOption', '    option: CourtlyGraces'],
    'Experienced Smuggler': ['  grants:', '  - !type:CFGrantOption', '    option: ExperiencedSmuggler'],
    'Terrain Expertise': ['  choices:', '  - kind: Terrain', '  grants:', '  - !type:CFGrantTerrainExpertise'],
    'Assurance': ['  choices:', '  - kind: Named', '    options: [Acrobatics, Arcana, Athletics, Crafting, Deception, Diplomacy, Intimidation, Lore, Medicine, Nature, Occultism, Performance, Religion, Society, Stealth, Survival, Thievery]', '  grants:', '  - !type:CFGrantAssurance'],
    'Specialty Crafting': ['  choices:', '  - kind: Named', '    options: [Blacksmithing, Glassmaking, Leatherworking, Stonemasonry, Tailoring, Woodworking]', '  grants:', '  - !type:CFGrantCraftSpecialty'],
    'Additional Lore': ['  trainedSkills:', '  - Lore', '  choices:', '  - kind: Named', '    options: [LoreAcademia, LoreArchitecture, LoreCircus, LoreEngineering, LoreFarming, LoreFishing, LoreFortuneTelling, LoreGames, LoreGuild, LoreHerbalism, LoreHunting, LoreLabor, LoreLegal, LoreLibrary, LoreMercantile, LoreMidwifery, LoreMilling, LoreMining, LoreSailing, LoreScouting, LoreScribing, LoreStabling, LoreTanning, LoreTheater, LoreUnderworld, LoreWarfare]', '  grants:', '  - !type:CFGrantAdditionalLore'],
}


# What a working feat does in this game, in place of the site's one line summary.
NOTES = {
    'Alchemical Crafting': "When you mix an elixir, bomb or poison outside a cauldron, it never bursts and only a sixth of it spoils, not a third.",
    'Magical Crafting': "When you mix a magic potion outside a cauldron, it never bursts and only a sixth of it spoils, not a third.",
    'Incredible Initiative': 'The +2 circumstance bonus to initiative rolls is TBA.',
    'Assured Identification': "On a critical failure when identifying magic, you fail without learning false information.",
    'Quick Identification': "Identify Magic takes two actions, or one when using a skill you have mastered.",
    'Charming Liar': "A critical success when you Lie about your standing improves the listener's attitude by one step, once per conversation.",
    'Glad-Hand': "Try to make a first impression immediately. After a failed introduction you can talk for 15 seconds to replace that result.",
    'Lie to Me': "In conversation, use your Deception DC if it beats your Perception DC against a Lie. This can expose a false lead when you Gather Information.",
    'Group Coercion': "You can Coerce nearby listeners with one check. The limit is 5 listeners, 10 at expert and 25 at master Intimidation.",
    'Group Impression': "Make an Impression on up to 10 listeners without penalty, 20 at expert Diplomacy and 50 at master.",
    'Hobnobber': "Gather Information in half the time. At master Diplomacy, a critical failure on this check becomes a failure.",
    'Impressive Performance': "Make an Impression with Performance instead of Diplomacy. Perform for 10, 60 or 120 world minutes to impress up to 10, 20 or 50 listeners without a group penalty. They must stay for the entire show.",
    'Lasting Coercion': "A successful Coerce secures passage or a discount for 20 minutes instead of 10.",
    'Lengthy Diversion': "On a critical success when you Create a Diversion, stay hidden from that observer for a second round unless you give yourself away.",
    'Quick Coercion': "You need only one round of conversation to Coerce a listener outside combat.",
    'Quick Disguise': "Prepare a disguise in one world minute. At master Deception, spend three actions to prepare it immediately.",
    'Ride': "Automatically succeed when commanding a trained mount you ride to move. Your own animal companion already follows your steering.",
    'Steady Balance': "You stay guarded while balancing. A successful Balance check becomes a critical success.",
    'Underwater Marauder': "Swimming no longer makes you off-guard. You ignore the penalty for bludgeoning and slashing melee attacks in water.",
    'Magical Shorthand': "Study a spell in 3 seconds. A success becomes a critical success. You can spend your daily job on copying a spell to reduce its cost.",
    'Acrobatic Performer': 'Perform (right-click yourself) uses Acrobatics when you are better at it than at Performance.',
    'Ancestral Paragon': 'You gain a 1st-level ancestry feat.',
    'Bon Mot': "Spend one action to roll Diplomacy against Will within 30 feet. Success lowers Perception and Will by 2, or 3 on a critical success, for a minute or until a retort. Critical failure gives you a penalty of 2 for a minute or until your next successful Bon Mot.",
    'Cat Fall': 'A fall counts as 10 feet shorter for you, which is one level.',
    'Continual Recovery': 'A creature you Treat Wounds on can be treated again after a sixth of the usual wait.',
    'Dirty Trick': "With a free hand, spend one action on a Thievery attack against Reflex. The foe is clumsy 1 for a round. A critical success lasts until the foe spends an action with a free hand to fix it. On a critical failure, you fall prone.",
    'Student of the Canon': "A critical failure on Religion checks to decipher religious writing or recall tenets becomes a failure. When recalling your own faith's tenets, a failure becomes a success and a success becomes a critical success.",
    'Untrained Improvisation': "Add your level minus 2 to untrained skill checks. This improves to level minus 1 at level 5 and your full level at level 7. Trained actions still require training.",
    'Fascinating Performance': "Spend one action to fascinate a foe within 30 feet for 6 seconds. A foe in combat requires a critical success. At expert Performance, right-click yourself to include up to four foes. At master, you can include ten. Observers are immune for one world hour after each attempt.",
    'Forager': 'Subsist (right-click yourself, Forage) never does worse than a success, and you find twice as much food.',
    'Intimidating Glare': 'You Demoralize with a look. You do not take -4 against a creature that does not understand the language you speak.',
    'Natural Medicine': 'Treat Wounds and Battle Medicine use Nature when you are better at it than at Medicine.',
    'Pet': 'You have a pet. Choose it on the Pet tab. It follows you and does not fight.',
    'Pickpocket': 'Steal (right-click a creature) takes from a pocket without the -5 penalty.',
    'Powerful Leap': 'Your Leap and your Long Jump carry 5 feet farther.',
    'Titan Wrestler': 'Disarm, Grapple, Reposition, Shove or Trip a creature up to two sizes larger, or three if legendary in Athletics.',
    'Quick Jump': 'High Jump and Long Jump cost 1 action instead of 2.',
    'Quick Repair': 'Repair (right-click a damaged shield) takes 3 seconds instead of 12.',
    'Quick Squeeze': 'Squeeze through a rock crevice at half your Speed instead of spending 15 seconds per tile.',
    'Robust Recovery': 'When you succeed at Treat Poison or Treat Disease, the patient gets +4 to the next save instead of +2.',
    'Virtuosic Performer': '+1 circumstance bonus to Performance checks.',
    "Streetwise": "Gather Information with Society when you are better at it than at Diplomacy. Knowing local news with no one to ask is TBA.",
    "Dubious Knowledge": "When you fail to Recall Knowledge, you learn one true thing and one false thing, and cannot tell which is which. A critical failure still only misleads you.",
    "Experienced Professional": "When you Earn Income with Lore, a critical failure is a failure. At expert Lore, a failure pays twice as much.",
    "Crafter's Appraisal": "Identify Magic on an item with Crafting when that is your best skill for it. The item's tradition never makes it harder.",
    "Experienced Tracker": "Look for tracks (right-click yourself) without standing still. Moving while you look gives -5 to the check, unless you are a master of Survival.",
    "Combat Climber": "Climb with one hand full. The other must be free, so a weapon held in both hands has to go.",
    "Risky Surgery": "Right-click a patient with a healer's toolkit for risky surgery. It deals 1d8 slashing damage first. You then get +2 to Treat Wounds, and a success is a critical success.",
    "Bargain Hunter": "Earn Income with Diplomacy at a quest board. If you have this feat from level 1, you start with 2 gp more. Hunting for a discount on one item is TBA.",
    "Recognize Spell": "When an enemy you can see casts a spell, your reaction tells you which. A common spell up to rank 2 takes no check (rank 4 as an expert, 6 as a master). For others you roll the skill of the spell's tradition. A critical success gives +1 to your AC or save against it, and a critical failure names the wrong spell. Spells you can cast yourself cost no reaction. On the Reactions tab, put Reactive Strike above this to save your reaction for casters in reach.",
    "Oddity Identification": "+2 circumstance bonus to Occultism checks to Identify Magic on an item with the mental, possession, prediction or scrying trait.",
    "Train Animal": "Right-click a trained mount to teach it one command. This is your job for the day: a Nature check against its Will DC. Once it has learned a command it obeys you without a check. On a critical success you can still do another job today.",
    "Courtly Graces": "Use Society in place of Diplomacy to Make an Impression on a shopkeeper or a tribe's leader. With a prepared disguise kit you can pass as a noble, using Society in place of Deception.",
    "Experienced Smuggler": "When you Conceal an Object (right-click a small item in your hand), your die counts as at least 10, or 15 as a master of Stealth. If you know Underworld Lore, Earn Income with Lore pays as if you were one level higher.",
    "Terrain Expertise": "Pick a terrain. You get +1 circumstance bonus to Survival checks while you are in it. The game reads the terrain from the ground, the roof, and the water, trees and rocks near you.",
    "Assurance": "Pick a skill. While you are trained in it, a button beside the temperature icon switches Assurance on or off. While it is on you do not roll that skill: the result is 10 plus your proficiency bonus, with no other bonus or penalty.",
    "Specialty Crafting": "Pick a kind of goods. You get +1 to Craft them at a workbench, or +2 as a master of Crafting. What a recipe takes most of decides its kind.",
    "Additional Lore": "Pick a Lore and become trained in it. Your Lore improves to expert at level 3 and master at level 7.",
}


def fetch():
    query = {
        'size': 2000,
        '_source': ['name', 'level', 'trait', 'primary_source', 'prerequisite', 'summary', 'actions'],
        'query': {'bool': {'filter': [{'term': {'type': 'Feat'}}, {'term': {'trait': 'General'}}, {'range': {'level': {'lte': 4}}}]}},
    }
    request = urllib.request.Request(
        'https://elasticsearch.aonprd.com/aon/_search', json.dumps(query).encode(),
        {'Content-Type': 'application/json', 'User-Agent': 'CarpFinder feat import'})
    with urllib.request.urlopen(request, timeout=60) as response:
        return [hit['_source'] for hit in json.load(response)['hits']['hits']]


def feat_id(name):
    return 'CF' + re.sub(r'[^A-Za-z0-9]', '', name.title())


def feat_key(name):
    return 'cf-feat-' + re.sub(r'(?<=[a-z0-9])(?=[A-Z])', '-', feat_id(name)[2:]).lower()


def ftl_value(text):
    """Fluent reads braces as code, and a leading . [ or * as syntax."""
    text = text.replace('{', '\0').replace('}', '{"}"}').replace('\0', '{"{"}')
    if not text:
        return '{""}'
    return '{"' + text[0] + '"}' + text[1:] if text[0] in '.[*' else text


def quote(text):
    return json.dumps(text, ensure_ascii=False)


def clean(text):
    return re.sub(r'\s+', ' ', re.sub(r'<[^>]+>', '', text or '')).strip()


def required_rank(prerequisite):
    """A single skill rank the game can check. Anything more complicated stays text, shown to the player."""
    found = []
    for rank, skill in re.findall(r'\b(trained|expert|master|legendary) in ([A-Z][a-z]+)', prerequisite or '', re.I):
        if skill.title() in SKILLS:
            found.append((skill.title(), RANKS[rank.lower()]))
    return found[0] if len(found) == 1 and ' or ' not in prerequisite and ' one of ' not in prerequisite else None


def main():
    feats = {}
    for feat in fetch():
        traits = feat.get('trait') or []
        if feat.get('primary_source') not in SOURCES or 'Archetype' in traits:
            continue
        feats[feat['name']] = feat

    lines = ['# General and skill feats through level 4. Made by .agent/port-scripts/general_feats.py: edit that, not this.', '']
    locale = []
    for name in sorted(feats):
        feat = feats[name]
        traits = [t for t in feat['trait'] if t not in ('General', 'Skill')]
        prerequisite = clean(feat.get('prerequisite'))
        key = feat_key(name)
        lines += ['- type: cfFeat', f'  id: {feat_id(name)}', f'  name: {key}', f'  description: {key}-desc']
        locale += [f'{key} = {ftl_value(name)}', f'{key}-desc = {ftl_value(NOTES.get(name) or clean(feat.get("summary")))}']
        lines.append(f'  category: {"Skill" if "Skill" in feat["trait"] else "General"}')
        lines.append(f'  level: {feat["level"]}')
        if traits:
            lines.append('  traits:')
            lines += [f'  - {quote(t)}' for t in traits]
        if prerequisite:
            lines += ['  prerequisites:', f'  - {quote(prerequisite)}']
        rank = required_rank(prerequisite)
        if rank:
            lines += [f'  requiresSkill: {rank[0]}', f'  requiresRank: {rank[1]}']
        if feat.get('actions') in ACTIONS:
            lines.append(f'  action: {ACTIONS[feat["actions"]]}')
        lines += WORKING.get(name, ['  pendingAction: true']) + ['']

    with open(OUT, 'w', encoding='utf-8', newline='\n') as f:
        f.write('\n'.join(lines).rstrip('\n') + '\n')

    with open(LOCALE, 'w', encoding='utf-8', newline='\n') as f:
        f.write('\n'.join(sorted(locale)) + '\n')

    print(len(feats), 'feats', sum('Skill' in f['trait'] for f in feats.values()), 'skill')
    if len(sys.argv) > 1:
        print('\n'.join(sorted(feats)))


if __name__ == '__main__':
    main()
