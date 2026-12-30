"""Writes .agent/magic-items-catalog.md: every Pathfinder 2e magic item of level 0 to 10 the game does not have yet.

Reads Archives of Nethys' own search index, and marks an item as ours when a prototype names its page or its name.
Run it again after importing a batch. `python .agent/port-scripts/magic_catalog.py [cached.json]`
"""
import collections, glob, json, os, re, sys, urllib.request

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
FIELDS = ["name", "level", "price_raw", "text", "url", "trait", "rarity", "primary_source", "remaster_id",
          "item_category", "item_subcategory", "category"]
# Books whose notice is in licenses/ORC.md or licenses/OGL.md. An item of another needs its notice first.
LICENSED = {
    "Player Core", "Player Core 2", "GM Core", "Monster Core", "War of Immortals", "Battlecry!", "Impossible Magic",
    "Guns & Gears", "Guns & Gears (Remastered)", "Treasure Vault (Remastered)", "Dark Archive (Remastered)",
    "Howl of the Wild", "Tian Xia Character Guide", "Cheliax, Infernal Inheritance", "High Seas", "Rival Academies",
    "Draconic Codex", "Divine Mysteries", "Shining Kingdoms", "Core Rulebook", "Ancestry Guide", "Character Guide",
    "Gods & Magic", "PFS Guide", "Secrets of Magic", "Dark Archive", "Bestiary", "Gamemastery Guide",
}
KINDS = {"Worn Items", "Held Items", "Staves", "Spellhearts", "Wands", "Grimoires", "Cursed Items", "Apex Items", "Runes",
         "Consumables", "Tattoos", "Figurehead", "Structures", "Artifacts", "Intelligent Items", "Relics"}
SPECIFIC = {"Specific Magic Weapons", "Specific Magic Armor", "Specific Shields"}


def fetch():
    items = {}
    for level in range(11):
        query = {"size": 5000, "_source": FIELDS, "query": {"bool": {"filter": [
            {"terms": {"category": ["equipment", "shield", "weapon", "armor"]}}, {"term": {"level": level}}]}}}
        request = urllib.request.Request("https://elasticsearch.aonprd.com/aon/_search", json.dumps(query).encode(),
                                         {"Content-Type": "application/json", "User-Agent": "Mozilla/5.0"})
        for hit in json.load(urllib.request.urlopen(request, timeout=120))["hits"]["hits"]:
            items[hit["_id"]] = hit["_source"]
    return items


def main():
    items = json.load(open(sys.argv[1], encoding="utf-8")) if len(sys.argv) > 1 else fetch()
    text = "".join(open(f, encoding="utf-8-sig").read()
                   for f in glob.glob(ROOT + "/Resources/Prototypes/_CF/Entities/Objects/**/*.yml", recursive=True))
    pages = set(re.findall(r"(Equipment|Shields|Weapons|Armor)\.aspx\?ID=(\d+)", text))
    names = {n.strip().strip("\"'").lower() for n in re.findall(r"^  name: (.*)$", text, re.M)}
    # Runes are named "flaming rune", and those only found on an item have their name in property_runes.yml.
    names |= {re.sub(r" rune( \(.*\))?$", "", n) for n in names if " rune" in n}
    runes = open(ROOT + "/Resources/Prototypes/_CF/Items/property_runes.yml", encoding="utf-8").read()
    names |= {n.strip().lower() for n in re.findall(r"^  name: (.*)$", runes, re.M)}
    books = collections.defaultdict(lambda: collections.defaultdict(dict))
    ours = set()
    for item in items.values():
        kind = item.get("item_category") or ""
        specific = item.get("item_subcategory") in SPECIFIC
        if item.get("remaster_id") or not (kind in KINDS or specific):
            continue
        traits = set(item.get("trait") or [])
        # Alchemical items, ammunition with no magic and the like are not magic items.
        if kind == "Consumables" and not traits & {"Magical", "Arcane", "Divine", "Occult", "Primal"}:
            continue
        page = re.search(r"/(\w+)\.aspx\?ID=(\d+)", item["url"])
        if not page:
            continue
        if page.groups() in pages or re.sub(r" \(\+1\)$", "", item["name"].lower()) in names:
            ours.add(page.groups())
            continue
        group = item.get("item_subcategory") if specific else kind
        entry = books[item["primary_source"]][group].setdefault(page.groups(), [])
        entry.append((item["level"], item.get("price_raw") or "", item["name"], item.get("rarity") or "common"))

    def total(book):
        return sum(len(group) for group in books[book].values())

    known = sorted((b for b in books if b in LICENSED), key=total, reverse=True)
    others = sorted((b for b in books if b not in LICENSED), key=total, reverse=True)
    out = ["# Magic items still to import", "",
           "Written by `.agent/port-scripts/magic_catalog.py`. Do not edit it: import a batch and run the script again. Every magic",
           "item of level 0 to 10 on Archives of Nethys that no prototype names yet. A page with several grades is one line.",
           "Items of level 11 and up are never listed, though a page may have such grades too. Nothing here is decided: some need",
           "a system we do not have, and some make no sense in real time. See `magic-items-plan.md` for those that were looked at.", "",
           f"{len(ours)} pages are in the game. {sum(map(total, books))} are not: {sum(map(total, known))} from books whose licence notice we have, "
           f"and {sum(map(total, others))} from others.", "",
           "| Book | Pages left |", "| --- | ---: |"]
    out += [f"| {book} | {total(book)} |" for book in known]
    for title, chosen in (("Books we have the notice of", known), ("Books that need their notice first", others)):
        out += ["", f"## {title}"]
        for book in chosen:
            out += ["", f"### {book} ({total(book)})"]
            for group in sorted(books[book]):
                out += ["", f"**{group}**", ""]
                lines = []
                for (page, number), grades in books[book][group].items():
                    grades = sorted(set(g for g in grades if g[1])) or sorted(set(grades))
                    name = min((g[2] for g in books[book][group][(page, number)]), key=len)
                    rarity = next((f", {g[3]}" for g in grades if g[3] != "common"), "")
                    cost = "; ".join(f"L{g[0]}" + (f" {g[1]}" if g[1] else "") for g in grades)
                    lines.append(f"- [{name}](https://2e.aonprd.com/{page}.aspx?ID={number}): {cost}{rarity}")
                out += sorted(lines)
    with open(ROOT + "/.agent/magic-items-catalog.md", "w", encoding="utf-8", newline="\n") as file:
        file.write("\n".join(out) + "\n")
    print(len(ours), "ours,", sum(map(total, books)), "left")


main()
