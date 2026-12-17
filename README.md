# Snippets

**Text you type over and over, one shortcut away.**

Snippets is a small Windows tray app for the replies, sign-offs, queries and boilerplate you keep retyping. While you're typing anywhere, press **Win+Alt+S**, type a few letters to find the snippet, and press **Enter**: it's pasted right where you were. Or give a snippet an abbreviation like `;sig` and just type that. It runs entirely on your computer: no accounts, no network, no telemetry.

## What it does

- **Paste anywhere.** Works in email, chat, ticketing tools, browsers, editors: anywhere you can paste with Ctrl+V.
- **Type an abbreviation instead.** Type `;sig` (or whatever you choose) in Outlook, Notepad, Salesforce or anywhere else, and it turns into the snippet as you type it (see below).
- **Find it fast.** Search by name, abbreviation, tags or the text itself. Recently used snippets are listed first.
- **Formatting comes along.** Links, bold, bullets, numbering and indents are kept, both when you save copied text and when you paste (see below).
- **Turn copied text into a snippet.** Copy something, open Snippets and click **+ From clipboard**. The name is filled in from the first line, and you can change it.
- **Or write one from scratch** with **+ New**.
- **Your own fill-ins.** Put anything in braces, like `{first name}` or `https://{subdomain}.example.com`, and Snippets asks for it each time you paste (see below).
- **Built-in fill-ins.** These fill themselves in when a snippet is pasted:

  | Fill-in | Becomes |
  | --- | --- |
  | `{date}` | today's date, short (11/13/2026) |
  | `{longdate}` | today's date, long (Friday, November 13, 2026) |
  | `{time}` | the current time |
  | `{day}` | the day of the week |
  | `{clipboard}` | whatever text was on your clipboard |

- **Your clipboard is left alone.** After pasting, Snippets puts back whatever you had copied before, including formatted text, images and files. You can turn this off in the tray menu.

## Abbreviations

Give a snippet an **abbreviation** in the editor, like `;sig` or `;addr`. Then, wherever you're typing, type the abbreviation and it's replaced by the snippet straight away. No shortcut, no window.

- **Works anywhere you can paste:** Outlook, Teams, Word, Notepad, and Salesforce or any other website in your browser. Formatting comes along, the same as pasting.
- **Fill-ins work too.** If the snippet asks for something like `{first name}`, the fill-in form pops up first. Press **Esc** to cancel and your abbreviation is left as you typed it.
- **Start it with a symbol.** `;sig` is a good choice because you'd never type it by accident, and autocorrect leaves it alone. An abbreviation made only of letters, like `btw`, works too, but only as a word of its own: it won't fire in the middle of `abtw`.
- **Capitals don't matter.** `;SIG` works the same as `;sig`.
- **Rules:** 2 to 24 characters, no spaces. Because abbreviations expand the moment they're typed, one can't be part of another: with `;sig` you can't also have `;si` or `;sig2`. The editor tells you if there's a clash.
- **Abbreviations show** on the right of each snippet in the Snippets window.
- **Turn it off** with **Expand abbreviations as I type** in the tray menu.

**Privacy:** to spot abbreviations, Snippets watches what you type in other apps. It keeps only the last few characters, in memory, and forgets them whenever you click, switch windows or move the caret. Nothing you type is saved or sent anywhere. It doesn't expand inside classic Windows password boxes.

**Things that can get in the way:**

- **Autocorrect or autocomplete** (Outlook's autocorrect, a browser's suggestions, a lookup field in Salesforce) can change your abbreviation before Snippets sees it finished. A symbol at the start, like `;`, usually avoids this.
- **Programs running as administrator** don't let regular apps watch or type into them, so abbreviations don't expand there.
- **Remote desktops and virtual machines:** it depends on whether the remote session shares your clipboard.

## Formatting

Snippets can be **formatted** (bold, italic, underline, links, bulleted and numbered lists, indents) or **plain text**.

- **+ From clipboard** keeps the formatting of what you copied, whether from Outlook, a web page, Word or Teams.
- In the editor, the toolbar does **B** / *I* / U, lists, indent and outdent, **Link** (or Ctrl+K) and **Clear formatting**. Ctrl+B, Ctrl+I and Ctrl+U work too, and you can paste formatted text straight into the editor.
- The **Keep formatting** checkbox switches a snippet between formatted and plain text. New snippets start formatted; text copied without formatting starts plain.
- When you paste a formatted snippet, Snippets puts **both** versions on the clipboard. Apps that understand formatting (Outlook, Teams, Word, Gmail and most web editors) get the formatted version; plain-text boxes (subject lines, Notepad, search fields) get the text.
- Fill-ins work in formatted snippets too, including inside link addresses, like `https://{subdomain}.example.com`. Keep each fill-in all one style: if half of `{first name}` is bold, Snippets will ask you to fix it before saving.
- Formatted snippets don't set a font, so they match the font of wherever you paste them, unless the text you copied had its own fonts or colors.
- For safety, scripts, embedded content and page-wide styles are removed from formatted text when it's saved.

The editor and preview use the web-page engine built into Windows, so no extra software is needed.

## Your own fill-ins

Write any name in braces where something changes each time:

```
Hi {first name},

You can log in here: https://{subdomain}.example.com
```

When you paste that snippet, a small form asks for **first name** and **subdomain**, with a live preview of the finished text. Press **Enter** to paste.

- **Your recent answers are remembered** for each name (the last 10), so a subdomain you use often is already filled in or one pick away in the drop-down. Turn this off, or clear what's been remembered, from **Options** in the Snippets window (or the tray menu). To forget a single answer (a typo, say), open its drop-down, highlight it and press **Shift+Delete**. Remembered answers are kept in `%AppData%\Snippets\recent-values.json`.
- **Names work everywhere they appear.** Use `{first name}` three times and you're asked once. Capitalization doesn't matter.
- **Names** start with a letter and can contain letters, numbers, spaces, `-` and `_`.
- **Double braces are left alone**, so templates like Angular's `{{ title }}` paste exactly as written.
- In the editor, **Insert a fill-in → Your own fill-in** adds one for you, and the line under the text shows what the snippet will ask for.

## Keyboard

| Key | In the Snippets window |
| --- | --- |
| Type | search |
| ↑ / ↓ | move through the list |
| Enter | paste into the window you came from (or copy, if you opened Snippets from the tray) |
| Ctrl+Enter | copy instead of pasting |
| Ctrl+N | new snippet (uses your search text as the name) |
| Ctrl+Shift+N | new snippet from the clipboard |
| Ctrl+E | edit the selected snippet |
| Delete | delete the selected snippet (asks first) |
| Esc | close |

In the editor, **Ctrl+S** saves. In the fill-in form, **Enter** pastes, **Ctrl+Enter** copies instead and **Esc** cancels.

## Where your snippets are kept

In one file: `Documents\Snippets\snippets.json`. It's plain text, so you can back it up, move it to another PC or look inside it. Every save keeps the previous version as `snippets.json.bak`. If the file is ever damaged, Snippets keeps a copy of it rather than overwriting it.

Snippets saves its own settings in `%AppData%\Snippets\settings.json`.

## Install and run

**Requirements:** Windows 10 or 11 and the [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0) (x64).

1. Download `Snippets.exe` from the [Releases](../../releases) page, or build it yourself (see below).
2. Run it. A notes icon appears in your system tray and the Snippets window opens with four examples. Two have abbreviations to try: type `;today` or `;fu` anywhere.
3. Click into any text box anywhere, press **Win+Alt+S**, pick a snippet and press **Enter**.

Running `Snippets.exe` again while it's already running just opens the window.

### Tray menu (also under **Options** in the Snippets window)

- **Open Snippets**
- **New snippet...** and **New snippet from clipboard...**
- **Expand abbreviations as I type** (on by default)
- **Put my clipboard back after pasting** (on by default)
- **Remember what I fill in** (on by default) and **Forget remembered fill-ins**
- **Start with Windows** (off by default; when on, Snippets adds itself to `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`)
- **Open snippets folder**
- **Quit Snippets**

If another app already uses Win+Alt+S, Snippets uses **Ctrl+Alt+Shift+S** instead. The tray menu shows which shortcut is active.

### Good to know

- Snippets pastes by switching back to your window and pressing Ctrl+V for you. If it can't switch back, it leaves the snippet on your clipboard and tells you to press Ctrl+V yourself.
- Windows doesn't let regular apps type into programs running as administrator, so pasting into those may not work. Use **Copy** (Ctrl+Enter) and paste manually.

## Build from source

Requires the [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0).

Double-click `build.cmd`, or run:

```
cd src
dotnet publish Snippets.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o ../app
```

The finished app is written to `app\Snippets.exe`. `build.cmd` also runs the self-tests and writes the results to `selftest.txt`.

`try-it.cmd` opens a scratch "test pad" window next to Snippets so you can try pasting without touching a real document. The test pad accepts formatted pastes and shows the HTML that arrived underneath.

### Self-tests

```
app\Snippets.exe --selftest results.txt
```

The tests use a temporary folder and never touch your real snippets. The exit code is 0 when every test passes.

### Project layout

```
src/
  Program.cs        entry point, single-instance handling
  TrayApp.cs        tray icon, menu, global shortcut
  PickerForm.cs     the main search / paste window
  EditorForm.cs     create and edit snippets
  FillForm.cs       asks for your own fill-ins before pasting
  HtmlSupport.cs    formatted snippets: HTML clipboard format, cleanup, formatted editor
  SnippetStore.cs   snippets file, search ranking, fill-ins, remembered answers
  Abbreviations.cs  abbreviation rules and matching what you type
  TypeWatcher.cs    watches typing in other apps for abbreviations
  PasteHelper.cs    switching back to your window, Ctrl+V, clipboard save/restore
  Support.cs        theme, settings, shortcut window, test pad
  SelfTest.cs       built-in tests
```

Plain WinForms on .NET 9, with no NuGet packages.

## License

[MIT](LICENSE). You're free to use, change and share Snippets, including commercially, as long as you keep the copyright notice.
