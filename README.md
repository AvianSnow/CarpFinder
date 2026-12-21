<div class="header" align="center">  
<img alt="Carps&Crypts" width="880" height="300" src="https://raw.githubusercontent.com/AvianSnow/CarpFinder/refs/heads/master/Resources/Textures/Logo/CarpsAndCryptsImage.webp">  
</div>

Carps & Crypts is an action roleplaying game on the Space Station 14 engine ([RobustToolbox](https://github.com/space-wizards/RobustToolbox)), played by the Pathfinder Second Edition rules. This repo holds everything needed to run and develop it.

## Links

<div class="header" align="center">  

[Website](https://spacestation14.com/) | [Discord](https://discord.ss14.io/) | [Forum](https://forum.spacestation14.com/) | [Mastodon](https://mastodon.gamedev.place/@spacestation14) | [Patreon](https://www.patreon.com/spacestation14) | [Steam](https://store.steampowered.com/app/1255460/Space_Station_14/) | [Standalone Download](https://spacestation14.com/about/nightlies/) 

[Carps&CryptsDiscord](https://discord.gg/Bsjb9UeHbD)

</div>

## Contributing

Anyone is welcome to help: ask in the [Carps&CryptsDiscord](https://discord.gg/Bsjb9UeHbD), and follow the [contribution guidelines](https://docs.spacestation14.com/en/general-development/codebase-info/pull-request-guidelines.html). We do not take translations on the main repo.

AI assistants have been used only for code. We do not accept AI-generated art, audio or other assets, or low-effort AI-generated code (YAML included). Single-line IDE autocomplete is fine.

## Building

```shell
git clone https://github.com/AvianSnow/CarpFinder.git
cd CarpFinder
python RUN_THIS.py
dotnet build
```

[More detailed build instructions.](https://docs.spacestation14.com/en/general-development/setup.html)

## License and credits

- Code: [MIT License](LICENSE.TXT), and the [Starlight License](licenses/Starlight.md) for some code ported from Starlight.
- The [optional kobold camp module](Modules/_CF/RimFortressGOAP/README.md) includes files adapted from RimFortress under the [MIT License with Commons Clause v1.0](Modules/_CF/RimFortressGOAP/LICENSE_RIMFORTRESS.TXT). It builds by default. Forks can omit it with `-p:EnableRimFortressGOAP=false` or remove its directory.
- Rules: [ORC License](licenses/ORC.md) and [Open Game License](licenses/OGL.md). Pathfinder is a trademark of Paizo Inc.; Carps & Crypts is not published, endorsed or approved by Paizo.
- [System Reference Document 5.2](licenses/SRD-5.2.md), under CC-BY-4.0.
- Assets: mostly [CC-BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/) or [CC-BY 4.0](https://creativecommons.org/licenses/by/4.0/); each file names its licence and author in the `meta.json` or `attributions.yml` beside it. Carps & Crypts is non-commercial, and some assets allow only [non-commercial use](licenses/NonCommercial.md).
- [Credits](licenses/CREDITS.md) for the forks, rules and price lists we build on.

If you run a server with code from this project, we would love it if you gave admin to "Birdie412" for adminmemes. This is a friendly request, not a condition of the license.
