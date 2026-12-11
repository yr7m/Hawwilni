# Keyboard Layout Converter Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A Windows tray app: select text anywhere, press a hotkey, and text typed on the wrong layout is converted in place (Arabic ⇄ English QWERTY).

**Architecture:** One pure `Converter` class (character map + direction detection) tested by a console self-check. One WinForms tray app that registers a global hotkey, copies the selection via simulated Ctrl+C, converts it, and pastes it back, restoring the clipboard afterwards.

**Tech Stack:** C# 5, WinForms, .NET Framework 4, built with `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`. Nothing else is installed.

**Spec:** `docs/2026-12-10-keyboard-converter-design.md`

## Global Constraints

- Language level is C# 5 (the built-in csc): no `$""` strings, `?.`, `=>` members, or `nameof`.
- No NuGet packages and no downloads. P/Invoke to `user32.dll` is allowed.
- Default hotkey: **Ctrl+Shift+Q**.
- Settings file: `%APPDATA%\KeyboardConverter\settings.txt`.
- Startup registry: `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, value name `KeyboardConverter`, data = quoted exe path.
- Tray menu, in Arabic, in this order: `يشتغل مع الويندوز` (checkable), `تغيير الاختصار…`, `خروج`.
- The folder is not a git repo, so the plan has no commit steps.

## Review Focus

1. **The hotkey's modifiers are still held when Ctrl+C is sent.** Ctrl+Shift+Q followed by C becomes Ctrl+Shift+C, which opens DevTools in browsers. Wait until Shift, Alt, and Win are released (1s timeout) before sending keys. Covered by the Task 2 manual check.
2. **No text is selected.** Clear the clipboard, send Ctrl+C, then wait up to 300 ms for text. If none arrives, restore the clipboard and do nothing. Task 2 manual check.
3. **The user's clipboard is lost.** Save the clipboard text before converting and restore it about 300 ms after the paste. Task 2 manual check.
4. **`لا` comes from one key (`b`).** Arabic→English matches the longest sequence first, so `لا` becomes `b`. Unit test in Task 1. `shortcut: English "gh" typed on the Arabic layout comes back as "b"; upgrade to a dictionary check if users complain.`
5. **Mixed text, digits, spaces, and newlines.** Characters not in the map pass through unchanged. Unit test in Task 1.

---

### Task 1: Converter and self-check

**Files:**
- Create: `src/Converter.cs`
- Create: `tests/ConverterTests.cs`
- Create: `build.ps1`

**Interfaces:**
- Produces: `static class Converter { static string Convert(string text); static bool HasArabic(string text); }`. `Convert` returns English if `HasArabic(text)`, otherwise Arabic.

The map uses the Windows Arabic (101) layout.

Unshifted keys:
`q ض w ص e ث r ق t ف y غ u ع i ه o خ p ح [ ج ] د a ش s س d ي f ب g ل h ا j ت k ن l م ; ك ' ط z ئ x ء c ؤ v ر b لا n ى m ة , و . ز / ظ ` ذ`

Shifted keys that produce Arabic:
`T لإ Y إ G لأ H أ B لآ N آ K ، P ؛ ? ؟ J ـ`

English→Arabic maps one character at a time. Arabic→English uses the reverse map, longest match first. Other uppercase Latin letters are lowercased before lookup, so caps lock still converts.

- [ ] **Step 1: Write `tests/ConverterTests.cs`** as a console `Main` that runs these assertions and prints `ALL PASS`, or exits with code 1 and the failing case:
  - `Convert("hello") == "اثممخ"` and `Convert("اثممخ") == "hello"`
  - `Convert("hgsghl") == "السلام"`. In reverse, `Convert("السلام") == "hgsbl"`, because longest match turns `لا` into `b` (Review Focus 4)
  - `Convert("b") == "لا"` and `Convert("لا") == "b"`
  - `Convert("HELLO") == "اثممخ"`
  - `Convert("ab 12\nc") == "شلا 12\nؤ"` (digits, space, and newline pass through)
  - `Convert("") == ""`
  - Round trip: for every unshifted key `k`, `Convert(Convert(k)) == k`
- [ ] **Step 2: Write `build.ps1`.** It runs csc twice: `tests/ConverterTests.cs` + `src/Converter.cs` → `bin/tests.exe`, and `src/*.cs` → `bin/KeyboardConverter.exe` (`/target:winexe /r:System.Windows.Forms.dll /r:System.Drawing.dll`). It runs `bin/tests.exe` and fails if that exits non-zero.
- [ ] **Step 3: Run `./build.ps1`.** Expected: the build fails because `Converter` is missing.
- [ ] **Step 4: Implement `src/Converter.cs`.**
- [ ] **Step 5: Run `./build.ps1`.** Expected: `ALL PASS`. The app build may still fail until Task 2.

### Task 2: Tray app, hotkey, settings, and startup

**Files:**
- Create: `src/App.cs`

**Interfaces:**
- Consumes: `Converter.Convert(string)`.

- [ ] **Step 1: Implement `src/App.cs`.**
  - `Main` holds a single-instance mutex `KeyboardConverter`. A second instance exits silently.
  - A hidden `Form` registers the hotkey (`RegisterHotKey` id 1) and handles `WM_HOTKEY` (0x0312) in `WndProc`.
  - A `NotifyIcon` uses `SystemIcons.Application` and the menu from Global Constraints.
  - Settings line format: `<modifiers>,<virtualKey>` (RegisterHotKey `MOD_*` flags, decimal). It is read at startup and falls back to the default when missing or invalid.
  - Hotkey handler: run Review Focus items 1–3, then `SendKeys.SendWait("^c")`, convert, set the clipboard, send `SendKeys.SendWait("^v")`, then restore.
  - `تغيير الاختصار…` opens a small dialog with a read-only TextBox that captures `KeyDown`. It requires at least one modifier plus a non-modifier key and shows the combo (e.g. `Ctrl+Shift+Q`). On OK, it unregisters the old hotkey and registers the new one. If registration fails, it shows `الاختصار مستخدم من برنامج ثاني، اختر غيره` and keeps the old hotkey. On success it saves.
  - `يشتغل مع الويندوز`: its checked state comes from the registry value existing. Clicking it adds or removes the value.
  - The tray tooltip shows the current hotkey.
- [ ] **Step 2: Run `./build.ps1`.** Expected: `ALL PASS`, and `bin/KeyboardConverter.exe` is built with no errors.
- [ ] **Step 3: Manual check.** Launch the exe, then:
  - In Notepad, type `اثممخ`, select it, and press Ctrl+Shift+Q. Expect `hello`.
  - In Notepad, convert `hgsghl` the same way. Expect `السلام`.
  - In a browser text box, the same conversion works and DevTools does not open.
  - With nothing selected, the hotkey does nothing and the clipboard keeps its old text.
  - Change the hotkey, restart the app, and the new hotkey still works.
  - Toggle `يشتغل مع الويندوز` and check the registry value appears and disappears.
