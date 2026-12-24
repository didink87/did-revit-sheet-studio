# Sheet Studio 1.2 Implementation Plan

> **For agentic workers:** executed natively (superpowers:executing-plans). The user approved the design and asked to run the work.

**Goal:** Page counter, page text in the title block, a shorter edit panel, and fixes for bugs that lose staged work.

**Architecture:** Page maths and staging live in Core and are unit tested. Revit only binds `SS_Halaman`, reads it and writes it inside the existing APPLY group. Page updates are derived from panel order, never stored in the ChangeSet.

**Tech Stack:** C# / .NET 8, WPF, Revit 2026 API, xUnit, ricaun.RevitTest.

**Spec:** `docs/superpowers/specs/2026-12-25-sheet-studio-v1.2-design.md`

## Global Constraints
- UI text in English, no em dash in new text; stored keys unchanged.
- Nothing is written to sheets before `Set up page numbers`.
- One APPLY = one Revit Undo step.

## Review Focus
- Title block with the label loaded before setup: the shared parameter exists but is unbound; setup must still bind it.
- Create while other changes are staged: page text waits for APPLY, because staged order is not in the model yet.
- Borrowed sheet: must not leave a page update pending forever.
- APPLY with only page updates pending: must be enabled and work.
- F5 with another document active: staged work stays with its own document.

### Task 1: Staged work is never lost (Core)
**Files:** `ChangeSet.cs`, `StudioViewModel.cs`, `BatchViewModel.cs`, `LayersViewModel.cs`, `CreateSheetViewModel.cs`, `ApplyExecutor.cs`; test `StagedWorkTests.cs`
**Produces:** `ChangeSet WithoutNoOps(IReadOnlyList<SheetSnapshot>)`, `ReloadReason.Segarkan`, `ApplyReport.Aborted`, `CreateSheetViewModel.CreateFailed`
- [ ] Failing tests for each proven bug, implement, run, commit

### Task 2: Page numbers (Core)
**Files:** create `Pages/PageNumbers.cs`; modify `Prefs.cs`, `SheetSnapshot.cs`, `IStudioGateway.cs`, `StudioViewModel.cs`; test `PageNumbersTests.cs`
**Produces:** `PageFormat { Garis, Dari, Of }`, `PageNumbers.Compute/Format`, `SheetSnapshot.PageText`, `StudioSnapshot.PagesReady`, `ApplyPlan.Pages`, `IStudioGateway.SetUpPagesAsync/WritePagesAsync`, `StudioViewModel.PageStatus/PageUpdates/SetUpPages`
- [ ] Failing tests, implement, run, commit

### Task 3: Page numbers (Revit)
**Files:** `ProjectParams.cs`, `SnapshotReader.cs`, `ApplyExecutor.cs`, create `PageWriter.cs`; test `PageTests.cs`
- [ ] Bind, read, write, borrowed and pre-loaded parameter cases; run in Revit; commit

### Task 4: Edit panel, preview, counter (WPF)
**Files:** `InspectorViewModel.cs`, create `Changes/PlanPreview.cs`, `InspectorPanel.xaml(.cs)`, `StudioPane.xaml(.cs)`, `PreviewWindow.xaml(.cs)`, `PreferencesWindow.xaml`, create `PageSetupWindow.xaml(.cs)`, `Theme/*.xaml`
- [ ] Core tests for old values and preview lines, build, UI smoke tests, screenshots light and dark, commit

### Task 5: Docs and version
- [ ] README, PANDUAN, version 1.2.0, full test run, commit
