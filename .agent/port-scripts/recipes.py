"""CP14 workbench recipes that resolve here -> craftingRecipe plus a CFFormula item. Prints every skip with its reason."""
import re,glob,collections,sys,os
from pathlib import Path
sys.path.insert(0,os.path.dirname(os.path.abspath(__file__))); import port as P
C=P.CP14+'/Resources/Prototypes/_CP14'
D='Resources/Prototypes/_CF'
RECIPES = Path(D) / 'Crafting'
FORMULAS = Path(D) / 'Entities/Objects/Formulas'
ents={};stacks=set();mats=set()
for f in glob.glob(D+'/**/*.yml',recursive=True)+glob.glob('Resources/Prototypes/Entities/**/*.yml',recursive=True):
    for b in re.split(r'(?m)^(?=- type: )',open(f,encoding='utf-8-sig').read()):
        i=re.search(r'(?m)^  id: (\S+)',b)
        if not i: continue
        if b.startswith('- type: entity'): ents[i[1]]=b
        if b.startswith('- type: stack'): stacks.add(i[1])
        if b.startswith('- type: material'): mats.add(i[1])
# Hand-authored recipes take precedence. Only ported.yml is generator-owned.
have = '\n'.join(p.read_text(encoding='utf-8-sig') for p in RECIPES.rglob('*.yml') if p.name != 'ported.yml')
ids=set(re.findall(r'(?m)^  id: (\S+)',have)); results=set(re.findall(r'(?m)^  result: (\S+)',have))
MAP={'CP14WeaponShieldWooden':'CFWoodenShield','CP14WeaponTowerShieldWooden':'CFTowerShield','CP14BaseCrossbow':'CFHeavyCrossbow','CP14BaseLightCrossbow':'CFCrossbow','CP14CrossboltIron':'CFBolt','CP14BowCombat':'CFShortbow'}
GROUPS={'WoodenPlanks':'CFWoodenPlanks','Stone':'CFStone','Cloth':'CFCloth'}
PRICE={0:50,1:100,2:200,3:300,4:500,5:800,6:1300,7:1800,8:2500,9:3000,10:4000}
# CP14's categories, folded into CFRecipeCategory. A recipe with none is sorted by what it makes.
CATS={'FloorTile':'Building','Carpet':'Building','Wallpaper':'Building','Tools':'Tools','Materials':'Materials','LeatherWorking':'Materials',
 'Weapon':'Weapons','Armor':'Armor','Clothing':'Clothing','Backpacks':'Bags','Satchels':'Bags','Explorers':'Bags','BackpackUpgrade':'Bags',
 'SatchelUpgrade':'Bags','ExplorerUpgrade':'Bags','Belts':'Bags'}
def category(b,tag,out):
    if 'Shield' in out: return 'Armor'
    c=re.search(r'(?m)^  category: (\S+)',b)
    if c and c[1] in CATS: return CATS[c[1]]
    if re.match(r'CFSeed|CFSack|CFFork|CFWeaponFork',out): return 'Farming'
    if 'Cooking' in tag or re.match(r'CFFood|CFPlate|CFBowl|CFCookingPot|CFFryingPan|CFMug|CFGoblet|CFBottle|CFCup',out): return 'Food'
    if re.search(r'Goblet|Mug|Spoon|Plate|Bowl|Cutlery',out): return 'Food'
    if re.search(r'Rope',out): return 'Tools'
    if re.match(r'CFVial|CFMortar|CFBaseAlchemy|CFDye',out): return 'Alchemy'
    if re.match(r'CFClothing(Back|Belt)',out): return 'Bags'
    if re.match(r'CFClothing',out): return 'Clothing'
    if re.search(r'Shield|Armor|Helmet',out): return 'Armor'
    if re.search(r'Bow|Crossbow|Bolt|Arrow|Sword|Dagger|Mace|Axe|Spear',out): return 'Weapons'
    if re.search(r'Bar\d|Sheet\d|Cloth\d|Leather\d|Planks\d|String|Buckle|Nail|Thread',out): return 'Materials'
    if re.search(r'Tile|Carpet|Wallpaper|Roof',out): return 'Building'
    if 'Furnace' in tag: return 'Materials'
    return None
def cv(x): return re.sub(r'^CP14','CF',x)
def name(i):
    seen=set()
    while i and i in ents and i not in seen:
        seen.add(i); b=ents[i]
        n=re.search(r'(?m)^  name: "?(.*?)"?\s*$',b)
        if n: return n[1]
        p=re.search(r'(?m)^  parent: *\[? *(\w+)',b); i=p[1] if p else None
    return None
def level(i):
    b=ents.get(i,''); m=re.search(r'type: CFItem\n    level: (\d+)',b)
    return int(m[1]) if m else 0
uncat=[];skip=collections.Counter();why=collections.defaultdict(list)
by_category = collections.defaultdict(list)
def no(reason,r): skip[reason]+=1; why[reason].append(r)
for f in sorted(glob.glob(C+'/Recipes/Workbench/**/*.yml',recursive=True)):
    for b in re.split(r'(?m)^(?=- type: )',open(f,encoding='utf-8-sig').read()):
        if not b.startswith('- type: CP14Recipe\n'): continue
        tag=re.search(r'(?m)^  tag: (\S+)',b)[1]; res=re.search(r'(?m)^  result: (\S+)',b)[1]
        rid=re.search(r'(?m)^  id: (\S+)',b)[1].replace('CP14','')
        short=res.replace('CP14','')
        if 'Vampire' in tag: no('vampire',short); continue
        out=MAP.get(res,cv(res))
        if out in results or rid in ids: no('already have',short); continue
        if out not in ents: no('result not ported',short); continue
        reqs=[];bad=None
        for m in re.finditer(r'(?m)^  - !type:(\w+)\n((?:    .*\n)*)',b):
            kind,body=m[1],m[2]
            cnt=re.search(r'count: (\d+)',body); cnt=int(cnt[1]) if cnt else 1
            if kind=='StackResource':
                s=cv(re.search(r'stack: (\S+)',body)[1])
                if s not in stacks: bad='stack '+s
                reqs.append(f'  - !type:CFStackRequirement\n    stack: {s}\n    count: {cnt}\n')
            elif kind=='StackGroupResource':
                s=GROUPS.get(re.search(r'group: (\S+)',body)[1])
                if s not in stacks: bad='group '+str(s)
                reqs.append(f'  - !type:CFStackRequirement\n    stack: {s}\n    count: {cnt}\n')
            elif kind=='ProtoIdResource':
                s=cv(re.search(r'protoId: (\S+)',body)[1])
                if s not in ents: bad='item '+s
                reqs.append(f'  - !type:CFItemRequirement\n    protoId: {s}\n    count: {cnt}\n')
            elif kind=='MaterialResource':
                s=cv(re.search(r'material: (\S+)',body)[1])
                if s not in mats: bad='material '+s
                reqs.append(f'  - !type:CFMaterialRequirement\n    material: {s}\n    count: {cnt}\n')
            else: bad=kind
        if bad: no('needs '+bad,short); continue
        cat=category(b,tag,out)
        if not cat: uncat.append(out); cat='Goods'
        ct=re.search(r'(?m)^  craftTime: (\S+)',b); rc=re.search(r'(?m)^  resultCount: (\d+)',b)
        ids.add(rid); results.add(out)
        recipe = f'- type: craftingRecipe\n  id: {rid}\n  tag: {tag.replace("CP14","CF")}\n  category: {cat}\n  craftTime: {ct[1] if ct else 1}\n  requirements:\n'+''.join(reqs)+f'  result: {out}\n'+(f'  resultCount: {rc[1]}\n' if rc else '')
        lv=level(out); nm=name(out) or re.sub(r'(?<!^)(?=[A-Z])',' ',rid).lower()
        price='' if lv==0 else f'  - type: CFItemPrice\n    copper: {PRICE.get(lv,4000)}\n'
        formula = f'- type: entity\n  parent: CFBaseFormula\n  id: CFFormula{rid}\n  name: formula ({nm})\n  components:\n  - type: CFFormula\n    recipes:\n    - {rid}\n'+price
        by_category[cat].append((recipe, formula))

if not by_category:
    sys.exit('No CP14 recipes found. Check CP14_ROOT before generating files.')

# Check both output trees before writing. A missing category can mean an incomplete checkout.
previous = set(RECIPES.glob('*/ported.yml')) | set(FORMULAS.glob('*/ported.yml'))
for path in previous:
    if path.parent.name not in by_category:
        sys.exit(f'No recipes found for {path.parent.name}. Check the source or retire {path} before regenerating.')
    if not path.read_text(encoding='utf-8-sig').startswith(('# CP14 workbench recipes.', '# One formula per recipe in Crafting/')):
        sys.exit(f'Unexpected file in a generated location: {path}')
for cat, pairs in sorted(by_category.items()):
    for base, entries, header in [
        (RECIPES, (r for r, _ in pairs), "# CP14 workbench recipes. Materials and craft times are CP14's. Stack groups use the plain material."),
        (FORMULAS, (f for _, f in pairs), f'# One formula per recipe in Crafting/{cat}/ported.yml.'),
    ]:
        dest = base / cat / 'ported.yml'
        dest.parent.mkdir(parents=True, exist_ok=True)
        dest.write_text(header + '\n\n' + '\n'.join(entries), encoding='utf-8')
print('recipes', sum(map(len, by_category.values())))
for k,v in skip.most_common(): print(k,v,sorted(set(why[k])))
print('sorted as Goods by default:',sorted(uncat))
