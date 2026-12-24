# Sheet Studio 1.2: design

Approved by the user on 2026-12-25.

## Intent
See how many pages the set has and which page is selected, print "12 / 247" in the title block without typing it,
make editing easier to read, and remove bugs that lose staged work.

## Page numbers
- Page = position in panel order, top to bottom, ignoring filter and collapse.
- Sheets hidden from the sheet list (eye off) and sheets marked for deletion are not pages.
- Counter at the top of the pane: `247 pages`; `Page 12 of 247`; `5 of 247 selected`; `Not counted (hidden from sheet list)`.

## Page text in the title block
- Shared text parameter `SS_Halaman` bound to Sheets. The user places one label with it in the title block family;
  the label's position and text size are the reference. The plug-in only fills the value.
- Opt-in per project: `Set up page numbers` creates the parameter, writes a shared parameter file for the family
  editor and shows the steps. Nothing is written to sheets before that.
- Written on APPLY and after create/duplicate. A page text that no longer matches counts as a pending change.
- Uncounted sheets get an empty text. Sheets borrowed by another user are skipped and reported.
- Format in Preferences: `12 / 247` (default), `12 dari 247`, `12 of 247`.

## Edit panel
- Order: number and title header, Title, Number (discipline, type, sequence), Title block, Show in sheet list,
  then folded Sheet parameters and Title tools, then Duplicate and Mark for deletion.
- Type slider becomes a named list. Title commits on Enter or when leaving the field.
- Changed fields show their previous value. Preview lists each change separately.
- Look: existing Sheet Studio light/dark theme. Dials ENERGY 1 / RHYTHM 1 / MOTION 1.

## Bugs
F5 drops staged work; refused APPLY drops staged work; batch rows edited after Preview use old data; false pending
changes (eye, title block, parameter focus); profile change ignored until reload; group eye always dim; Enter in the
sequence/search box opens the sheet; single-create failure reason hidden; low contrast in the dark theme.

## Approaches
1. Label in the title block + parameter (chosen): one setup per family, text belongs to the title block.
2. Text note per sheet: no label, but hundreds of loose notes to keep in sync.
3. Plug-in inserts the label: the API cannot create labels; copying one is unproven and rewrites user families.

## Out of scope
Per-discipline page counts, automatic label insertion, auto-apply.
