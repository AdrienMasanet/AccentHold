# Changelog

## 1.2.0

The accent menu now opens in Google Docs, Sheets and Slides, and in other editors that
draw their own text. The keyboard layout can also be chosen from the tray, AZERTY
included.

### Added

- **Google Docs, Sheets and Slides.** These editors draw their own text cursor and never
  tell Windows where it is. AccentHold now compares the window just before and just
  after a letter is typed, sees where it landed, and opens the menu there. Nothing in
  this is specific to Google: VLC and Blender, among others, work the same way. Both
  pictures only exist in memory, for a fraction of a second; nothing is stored or sent.
- **Keyboard layouts.** The tray menu shows the layout in use, whichever one is set in
  Windows, and can impose QWERTY, AZERTY or QWERTZ instead. So can `layout` in
  `config.ini`.
- **The tenth variant has a key of its own:** `0`.
- Keys sent by other tools, such as key remappers, open the menu like any others.

### Fixed

- **Letters completed by the application**, as in an address bar. Picking an accent only
  took the suggestion away and left the plain letter in front of the accent; the letter
  is now replaced.
- **AccentHold no longer goes deaf until it is restarted.** Windows silently drops the
  keyboard hook of an application it once judged too slow. The hook is now renewed
  whenever another window comes to the front.
- **Normal priority with the administrator option.** The scheduled task ran AccentHold
  below the other applications, which could delay it on a busy computer.
- **No invisible window left behind.** Once closed, the menu stayed where it had last
  opened, unseen but in front of everything, for any tool that looks for windows to
  find. It now waits away from the screen.

### Changed

- The installed application takes about 20 MB less.
- The code is split into smaller parts, and automated tests replay pictures recorded in
  real editors.

## 1.1.1

Holding a letter now opens the accent menu in far more applications, instead of
just repeating the key.

### Fixed

- **Text fields that keep their caret to themselves get a menu too.** Some editors
  draw their own caret and never tell Windows where it is. When the focused control
  is a writable text field, by the same accessibility signals the touch keyboard
  relies on, the menu now opens anchored to that field.
- **One busy or frozen application no longer stops the menu everywhere.** Caret
  lookups used to wait for each other, so a single unresponsive application made
  every hold fail for several seconds. Each lookup now runs on its own with a
  deadline.
- **Older applications on high-DPI screens** (the ones Windows stretches because they
  are not DPI-aware) get the menu at the caret instead of off to the side. Block
  carets, as in overwrite mode, are accepted as well.
- A browser-based application no longer gets a menu at the hidden caret it leaves
  behind once the focus has moved out of a text field.

## 1.1.0

Accent menus now work in applications built on web technology — WhatsApp,
Electron apps, browsers — and the menu opens after exactly the delay set in
`config.ini`, wherever you type.

### Added

- Support for Chromium-hosted applications (WebView2, WinUI, Electron). Their text
  fields live outside the usual focus chain, sometimes in another process, so the
  caret is now searched for across the whole window tree of the focused application.

### Fixed

- **The configured delay is honoured to the millisecond.** The caret is now located
  while the delay elapses instead of afterwards, so the menu no longer opens a few
  hundred milliseconds late in web applications.
- **The menu opens at the caret**, not at the start of the field. An empty selection
  has no rectangle of its own and some applications answer with the whole text block,
  so the insertion point is measured from the character just typed.
- **The first menu in an application is as fast as the next ones.** The popup window
  and the accessibility stack are built at startup, and ordinary typing keeps the
  current editor resolved.
- **The first menus in a chat application land on the caret.** While a web page is
  still building its accessibility tree, only a field holding keyboard focus is
  accepted, instead of whichever field answers first.
- Menus no longer appear at a fixed spot after closing and reopening an application:
  a remembered field is only reused while it still holds keyboard focus.
- A caret reported by another application, or one that is really a whole document,
  is ignored rather than used to place the menu in a corner of the screen.
- Repeated menus in the same application stay fast; the field that answered is
  remembered and accessibility lookups no longer run concurrently.

## 1.0.0

First release.

- Press and hold a letter to pick an accented variant with `1`-`9`, the arrows or
  the mouse, the way macOS does it.
- Accent tables taken from macOS, fully editable in `config.ini` along with the
  delay and the menu size.
- Layout-aware, translucent Windows 11 menu placed next to the text caret.
- Tray icon, optional start with Windows, optional elevated mode for apps that run
  as administrator.
