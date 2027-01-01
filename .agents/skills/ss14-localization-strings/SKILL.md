---
name: ss14-localization-strings
description: A guide to working with localization files (.ftl) and strings in Space Station 14. Use this skill when adding or changing game text, item descriptions and interface.
---

# SS14 Localization Strings (Russian)

This skill describes the rules and standards for working with localization strings in Space Station 14 (Fluent Translation Lists - FTL).

## Limit of responsibility

This skill covers FTL format, string structure, and localization practices.
Strict naming standards (format `ent-*`, `kebab-case`, name/desc length, English fallback fields in prototypes) are centralized in `ss14-naming-conventions`.
If there is a naming fragment here that diverges from `ss14-naming-conventions`, use `ss14-naming-conventions`.

## 1. File structure and paths

The `.ftl` files are located in `Resources/Locale/{CultureCode}/...`. For Russian this is `Resources/Locale/ru-RU/`.

### File types

* **Entity prototypes** (`ent-*` keys) go to `_prototypes`. The path repeats the path of the prototype file in lowercase:

    | Prototype in `Resources/Prototypes` | Translation in `Resources/Locale/<culture>` |
    | --- | --- |
    | `Entities/Objects/Tools/crowbars.yml` | `_prototypes/entities/objects/tools/crowbars.ftl` |
    | `_Sunrise/Actions/implants.yml` | `_prototypes/_sunrise/actions/implants.ftl` |

    * The folder depends on where the prototype is, not on who translates it. A vanilla entity translated by the fork stays in the vanilla folder: `_sunrise` is only for prototypes from `_Sunrise`.
    * Translations for other forks (`_Starlight` and similar) may stay in `_prototypes/_sunrise`.
    * Do not group translations of several prototype files into one: the auto-translation script moves them back.
* **Everything else** (popups, interface, reagents, recipes, tags) goes to `_strings`, for new fork strings to `_strings/_sunrise/<topic>`. Such keys must not appear in `_prototypes`.
    * Example: `Resources/Locale/ru-RU/_strings/_sunrise/medical/surgery.ftl`

### Fork strings

* Never append a fork string to a vanilla FTL file, create or extend a file in `_strings/_sunrise`. `ent-*` keys are not such strings: they follow the prototype path, see the table and the exception for other forks above.
* No `Sunrise edit` / `Sunrise added` markers in `ru-RU` files. A wrong vanilla translation is corrected in place, without a marker.
* Add every string to both `ru-RU` and `en-US`, with the same key and the same path.
* A new fork entity with a `name` needs `ent-<Id>` in `ru-RU`, otherwise players see the English name.
* Remove keys that nothing uses.

`check_locale.py` reports violations in the lines you changed, see `Before a PR` in `.agents/TESTING.md`.

## 2. String format and FTL syntax

### Standard Strings (Key-Value)

```ftl
# Simple key
my-system-message-hello = Hello, space!

# Multiline value (indentation required, use SPACE, not TAB)
my-system-popup-error =
    Access denied!
    Please contact an administrator.
```

### Strings for prototypes (Entities)

For entities (`EntityPrototype`), the engine automatically searches for rows by entity ID with the prefix `ent-`.
Use **Fluent** attributes (beginning with a dot) for descriptions and suffixes.

* **Name:** `ent-{PrototypeID} = item name`
* **Description:** Attribute `.desc`
* **Suffix (Editor Suffix):** Attribute `.suffix`

**Example:**
If there is a prototype with `id: Crowbar`

```ftl
ent-Crowbar = crowbar
    .desc = A tool for prying things open.
    .suffix = Tool
```

### 🚫 Anti-pattern: NOT English in YAML prototype
The fields `name`, `description`, `suffix` in the YAML prototype are fallback values.
They must be written in ENGLISH and comply with English localization.

### 🚫 Anti-pattern: Difference between names in YAML and FTL
The fields in the prototype must correspond to the English localization in FTL. Changing one requires changing the other.

### 🚫 Anti-pattern: Lack of tag escaping at the beginning of the line
If a line in an FTL begins with a tag, such as `[bold] Text [/bold]`, the first tag must be escaped.
The parser considers `[` at the beginning of a line to be a broken conditional structure.
If you need to start a line with a tag, you need to escape it using ZERO WHITESPACE.

Example when shielding is required
```ftl
ent-MyItem = item
    .desc =
    [bold] my long description[/bold]
```

Example when shielding is NOT required
```ftl
ent-MyItem = item
    .desc = [bold] my long description[/bold]
```

## 3. Localization inheritance

FTL does not support automatic row inheritance from a parent prototype the way YAML does. If you create a new prototype `CrowbarRed` with `parent: Crowbar`, you **must** create your own localization strings for it, otherwise it will be called `ent-CrowbarRed`.

However, it is possible to reference other lines within the FTL using attribute cross-references:

```ftl
ent-CrowbarRed = red crowbar
    .desc = { ent-Crowbar.desc }
```

## 4. Built-in functions and conditions

SS14 supports special FTL functions for declension and grammar.

### 🧬 Main functions (Functions)

* `THE($ent)`: Adds a definite article (English only).
* `SUBJECT($ent)`: Returns the subject pronoun (he/she/it) based on the gender of the entity.
* `OBJECT($ent)`: Returns the object pronoun (his/her/it).
* `GENDER($ent)`: Returns the gender of the entity (`male`, `female`, `epicene`, `neuter`) for selectors.
* `CAPITALIZE($text)`: Capitalizes the first letter.

### 🔀 Selectors

Used to change text based on gender or number.

**Example (Gender):**
```ftl
examine-verb-details = { GENDER($user) ->
    [male] He examines
    [female] She examines
    *[other] It is considering
} { THE($target) }.
```

**Example (Variables):**
```ftl
# $count - variable passed from code
reagent-container-name = { $count ->
    [one] Test tube
    *[other] Test tubes
}
```

### Shielding
If the text begins with a formatting tag (for example, `[bold]`), escape the opening parenthesis: `{"["}bold]Text`.

## 5. Naming & Style Guide

Follow these rules strictly. They set a unified visual style for the game.

### 📝 Naming Rules

1. **Names of items - with a small letter.**
    * Exception: Proper names or the beginning of a sentence (but in the inventory items are written with a small letter).
    * ✅ `ent-Crowbar = crowbar`
    * ✅ `ent-AccessCard = ID card`
    * ❌ `ent-Crowbar = Crowbar`

2. **Descriptions - capitalized.**
    *These are complete sentences.
    * ✅ `.desc = A useful tool.`
    * ❌ `.desc = a useful tool`

### 🎨 Description Style (Visual Style)

1. **Visuals only.**
    * The description should talk about what the character *sees* or *feels*.
    * Avoid dry technical data if it is not visible on the item (for example, “Deals 10 damage”).

2. **OOC is only allowed as an explicit OOC block.**
    * OOC phrases must begin with the prefix `OOC:`.
    * Without the `OOC:` marker, adding external game instructions is prohibited.
    * ❌ "Press the G button to activate."
    * ✅ "OOC: Press G button to activate."
    * ✅ "Looks heavy and durable."

### 🚫 Anti-patterns in FTL

1. **Hardcode paths:** Do not write paths to sprites or sounds in the localization.
2. **Duplicate Keys:** If a key is repeated in different files, the behavior may be unpredictable.
3. **Lack of arguments:** If the line requires the argument `{$user}`, and you did not pass it in the code, there will be an error.
4. **Tab Indentation:** Use spaces for indentation, tabs break the Fluent parser.

## Examples

**Fine:**
```ftl
ent-StandardRadio = handheld radio
    .desc = A portable communication device.

interaction-popup-blocked = { THE($user) } tries to open the door, but it is locked!
```

**Badly:**
```ftl
ent-StandardRadio = Handheld radio  # Starts with a capital letter
    .desc = used for communication (press T). # OOC info, lowercase

interaction-popup-blocked = The door is closed. # No context for who is trying to open it
```

## 6. Text formatting tags (Rich Text)

List of available formatting tags.

| Tag | Options | Description | Type |
| :--- | :--- | :--- | :--- |
| `color` | `#HEX` / `Name` | Text color. `[color=red]Text[/color]` | Double |
| `font` | `FontID`, `size` | Font/size. `[font=Default size=16]Text[/font]` | Double |
| `bold` | - | **Bold** | Double |
| `italic` | - | *Italics* | Double |
| `bolditalic` | - | ***Bold italics*** | Double |
| `head` | `1`-`3` | Title. `[head=1]Title[/head]` | Double |
| `bullet` | - | List marker ` · ` | Any |
| `cmdlink` | `command` | Executes a command when clicked | Double |
| `textlink` | `link` | Link to process in code (not URL!) | Double |
| `emoji` | `id` | Prototype Emoji | Single |
| `mono` | - | Monospace font (for code) | Double |
| `center` | - | Center alignment | Double |
| `keybind` | `name` | Shows the bind key. `[keybind="MoveUp"]` | Single |
| `scramble` | `rate`, `length`, `chars` | "Encrypted" changing text | Single |
| `protodata` | `text`, `comp`, `member` | Data from prototype (for Guidebook) | Single |
