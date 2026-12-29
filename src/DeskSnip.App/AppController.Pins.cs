using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using DeskSnip.App.Imaging;
using DeskSnip.App.Windows;
using DeskSnip.Core;

namespace DeskSnip.App;

internal sealed partial class AppController
{
    private bool persistingPins;
    private bool syncingTabWindows;
    private readonly HashSet<string> selectedPins = new HashSet<string>();
    private readonly System.Windows.Threading.DispatcherTimer pinSaveTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
    private readonly System.Windows.Threading.DispatcherTimer pinSelectionTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
    private static readonly uint PinProcessId = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
    private bool pinSelectionMouseDown;
    private void OpenPin(BitmapSource image, PinRecord record, bool restored, PixelRect region = default, BitmapSource? annotationBase = null, AnnotationDocument? annotations = null, bool activate = false)
    {
        if (!restored) { record.Topmost = Store.Settings.PinDefaultTopmost; record.Opacity = Store.Settings.PinDefaultOpacity / 100d; }
        var originalPath = Workspace.ImagePath(record.Id, true);
        var window = new PinWindow(image, record, changed => Workspace.SaveImage(record.Id, output => ImageFiles.WritePng(changed, output)), restored,
            File.Exists(originalPath) ? ImageFiles.Load(originalPath) : image, Store.Settings, region, annotationBase, annotations);
        window.RememberToolRequested = kind =>
        {
            if (Exiting || !Store.Settings.MarkRememberPinTool) return;
            try { var next = Store.Settings.Clone(); next.MarkLastPinTool = kind.ToString(); Store.SaveSettings(next); }
            catch (Exception) { Window.ShowNotice(L.Get("标注工具记忆未保存，已编辑图片仍保留。")); }
        };
        pins.Add(window);
        window.RecognizeRequested = imageToRead => RecognizeWithDialog(imageToRead, !Store.Settings.OcrDirectCopy && Store.Settings.OcrDialogOnPin);
        window.CopyTextRequested = imageToRead => RecognizeWithDialog(imageToRead, !Store.Settings.OcrDirectCopy && Store.Settings.OcrDialogOnCopy);
        window.DestroyRequested = () => DestroyPinRecords(new[] { window.Id });
        window.ServiceRecognitionRequested = RecognizeService;
        window.ServiceOperationRequested = RecognizeService;
        window.SettingsRequested = () => Store.Settings; window.QuickSaveRequested = QuickSaveImage;
        window.CopyRequested = imageToCopy => { CopyImage(imageToCopy); SaveAutomatically(imageToCopy, "Copy"); };
        window.SaveRequested = SaveImageManual;
        window.PresentationChanged = () =>
        {
            if (persistingPins || syncingTabWindows || Exiting) return;
            SyncTabGroupStateFrom(window);
            pinSaveTimer.Stop(); pinSaveTimer.Start(); Refresh();
        };
        window.SelectRequested = (pin, multiple) =>
        {
            if (!multiple && !selectedPins.Contains(pin.Id)) selectedPins.Clear();
            if (multiple && selectedPins.Contains(pin.Id)) selectedPins.Remove(pin.Id); else selectedPins.Add(pin.Id);
            foreach (var active in pins) active.Selected = selectedPins.Contains(active.Id);
            RefreshPinSelectionTimer();
        };
        window.MoveRequested = (pin, dx, dy) =>
        {
            foreach (var active in pins.Where(p => p == pin || (selectedPins.Contains(pin.Id) && selectedPins.Contains(p.Id)))) active.MoveByPhysical(dx, dy);
        };
        window.DragMoveUpdated = (pin, point) => UpdatePinDragMergeTarget(pin, point);
        window.DragMoveEnded = (pin, point) => CompletePinDragMerge(pin, point);
        window.DragMoveCanceled = _ => ClearAllMergePreviews();
        window.CycleTabRequested = (pin, step) => CyclePinTab(pin, step);
        window.ActivateTabRequested = id => ActivatePinTab(window.TabGroupId, id);
        window.CloseTabRequested = id => ClosePinRecords(new[] { id });
        window.RenameTabRequested = id => PromptRenamePinTab(id, window);
        window.DetachTabRequested = id => DetachPinTab(id);
        window.ReorderTabRequested = (id, index) => ReorderPinTab(window.TabGroupId, id, index);
        window.TabDragOutsideMoved = (id, point) => UpdateTabDragTarget(id, point);
        window.TabDragOutsideEnded = (id, point) => CompleteTabDrag(id, point);
        window.DissolveTabGroupRequested = () => DissolvePinTabGroup(window.TabGroupId);
        window.CloseTabGroupRequested = () => ClosePinTabGroup(window.TabGroupId);
        window.MergeTargetsRequested = pin => MergeTargetCandidates(pin);
        window.MergeIntoTargetRequested = (sourceId, targetId) => MergePinInto(sourceId, targetId);
        window.CanMergeSelectedRequested = () => selectedPins.Count >= 2 && selectedPins.Contains(window.Id);
        window.MergeSelectedRequested = () => MergePinsIntoTabGroup(selectedPins.ToArray());
        window.Closed += (_, _) =>
        {
            var oldTabGroup = window.TabGroupId;
            var oldPosition = window.GetPhysicalPosition();
            pins.Remove(window); selectedPins.Remove(window.Id); RefreshPinSelectionTimer();
            if (!Exiting)
            {
                try
                {
                    var latest = Workspace.Records.FirstOrDefault(p => p.Id == record.Id) ?? record;
                    Workspace.Update(window.CaptureRecord(latest));
                    Workspace.Close(record.Id);
                    if (!string.IsNullOrEmpty(oldTabGroup))
                    {
                        var remaining = pins.Where(p => p.TabGroupId == oldTabGroup).ToArray();
                        SyncTabMetadataFromWorkspace();
                        foreach (var other in remaining) other.SetPhysicalPosition((int)Math.Round(oldPosition.X), (int)Math.Round(oldPosition.Y));
                        ApplyPinVisibility();
                    }
                }
                catch (Exception error) { Ui.Error(Window, error, L.Get("保存钉图状态")); }
            }
            Refresh();
        };
        pinSaveTimer.Tick -= SavePinsTick; pinSaveTimer.Tick += SavePinsTick;
        window.Show(); ApplyPinVisibility(); Refresh();
        if (activate && window.IsVisible) { window.Activate(); window.Focus(); Keyboard.Focus(window); }
    }
    private void SavePinsTick(object? sender, EventArgs e) { pinSaveTimer.Stop(); PersistPins(); }
    private void RefreshPinSelectionTimer()
    {
        if (Exiting || selectedPins.Count == 0) StopPinSelectionWatch();
        else StartPinSelectionWatch();
    }
    private void StartPinSelectionWatch()
    {
        if (pinSelectionTimer.IsEnabled) return;
        pinSelectionMouseDown = (Native.GetAsyncKeyState(0x01) & 0x8000) != 0;
        pinSelectionTimer.Tick -= PinSelectionTick; pinSelectionTimer.Tick += PinSelectionTick;
        pinSelectionTimer.Start();
    }
    private void StopPinSelectionWatch()
    {
        pinSelectionTimer.Stop(); pinSelectionTimer.Tick -= PinSelectionTick; pinSelectionMouseDown = false;
    }
    private void PinSelectionTick(object? sender, EventArgs e)
    {
        var state = Native.GetAsyncKeyState(0x01);
        var down = (state & 0x8000) != 0;
        var pressed = down && !pinSelectionMouseDown || !down && (state & 0x0001) != 0;
        pinSelectionMouseDown = down;
        if (!pressed || selectedPins.Count == 0 || pins.Any(pin => pin.InlineEditing)) return;
        Native.GetCursorPos(out var point);
        Native.GetWindowThreadProcessId(Native.WindowFromPoint(point), out var processId);
        if (processId == PinProcessId) return;
        ClearPinSelection();
    }
    private void ClearPinSelection()
    {
        if (selectedPins.Count == 0) return;
        selectedPins.Clear();
        foreach (var pin in pins) pin.Selected = false;
        StopPinSelectionWatch();
        Refresh();
    }
    private void PersistPins()
    {
        pinSaveTimer.Stop(); persistingPins = true;
        try
        {
            var records = Workspace.Records.ToDictionary(p => p.Id);
            Workspace.UpdateMany(pins.Where(p => records.ContainsKey(p.Id)).Select(p => p.CaptureRecord(records[p.Id])).ToArray());
        }
        catch (Exception error) { if (!Exiting) Ui.Error(Window, error, L.Get("保存钉图布局")); }
        finally { persistingPins = false; }
    }
    private void RestoreActivePins()
    {
        foreach (var record in Workspace.Records.Where(p => p.Active))
        {
            try { OpenPin(ImageFiles.Load(Workspace.ImagePath(record.Id)), record, true); }
            catch (Exception) { Window.ShowNotice(L.Get("部分钉图无法恢复，原记录和图片保留。")); }
        }
    }
    private void ApplyPinVisibility()
    {
        SyncTabMetadataFromWorkspace();
        syncingTabWindows = true;
        try
        {
            foreach (var pin in pins)
            {
                var isActiveTab = string.IsNullOrEmpty(pin.TabGroupId) || Workspace.ActiveTabInGroup(pin.TabGroupId) == pin.Id;
                var show = !Workspace.Hidden && pin.WantedVisible && pin.GroupId == Workspace.CurrentGroupId && isActiveTab;
                if (show && !pin.IsVisible) { pin.Show(); if (Store.Settings.PinRescueOnShow) pin.Rescue(); }
                else if (!show && pin.IsVisible) pin.Hide();
            }
            RefreshPinTabBars();
        }
        finally { syncingTabWindows = false; }
    }
    private void SyncTabMetadataFromWorkspace()
    {
        var map = Workspace.Records.ToDictionary(p => p.Id);
        foreach (var pin in pins)
        {
            if (!map.TryGetValue(pin.Id, out var rec)) continue;
            pin.GroupId = rec.GroupId;
            pin.TabGroupId = rec.TabGroupId;
            pin.TabOrder = rec.TabOrder;
        }
    }
    private void RefreshPinTabBars()
    {
        var previous = syncingTabWindows;
        syncingTabWindows = true;
        try
        {
            var pinMap = pins.ToDictionary(p => p.Id);
            foreach (var pin in pins)
            {
                if (string.IsNullOrEmpty(pin.TabGroupId))
                {
                    if (pin.TabBarVisible) pin.UpdateTabBar(Array.Empty<PinTabItem>());
                    continue;
                }
                var members = Workspace.TabGroupMembers(pin.TabGroupId);
                if (members.Count < 2)
                {
                    if (pin.TabBarVisible) pin.UpdateTabBar(Array.Empty<PinTabItem>());
                    continue;
                }
                var activeId = Workspace.ActiveTabInGroup(pin.TabGroupId);
                var items = members
                    .Where(m => pinMap.ContainsKey(m.Id))
                    .Select(m => new PinTabItem(m.Id, pinMap[m.Id].Title, pinMap[m.Id].Bitmap, m.Id == activeId))
                    .ToArray();
                pin.UpdateTabBar(items);
            }
        }
        finally { syncingTabWindows = previous; }
    }
    private void SyncTabGroupStateFrom(PinWindow source)
    {
        if (string.IsNullOrEmpty(source.TabGroupId) || !source.IsVisible) return;
        var pos = source.GetPhysicalPosition();
        syncingTabWindows = true;
        try
        {
            foreach (var sibling in pins.Where(p => p != source && p.TabGroupId == source.TabGroupId))
            {
                sibling.SetPhysicalPosition((int)Math.Round(pos.X), (int)Math.Round(pos.Y));
                sibling.SyncTopmost(source.Presentation.Topmost);
            }
        }
        finally { syncingTabWindows = false; }
    }
    internal void ActivatePinTab(string tabGroupId, string targetId)
    {
        if (string.IsNullOrEmpty(tabGroupId) || string.IsNullOrEmpty(targetId)) return;
        var currentActiveId = Workspace.ActiveTabInGroup(tabGroupId);
        if (currentActiveId == targetId) return;
        var currentPin = pins.FirstOrDefault(p => p.Id == currentActiveId);
        var targetPin = pins.FirstOrDefault(p => p.Id == targetId);
        if (targetPin == null) return;
        if (currentPin != null && currentPin.InlineEditing) currentPin.CommitInlineEdit();
        var anchor = currentPin?.GetPhysicalPosition();
        var topmost = currentPin?.Presentation.Topmost;
        Workspace.ActivateTab(tabGroupId, targetId);
        syncingTabWindows = true;
        try
        {
            if (anchor.HasValue)
            {
                targetPin.SetPhysicalPosition((int)Math.Round(anchor.Value.X), (int)Math.Round(anchor.Value.Y));
                foreach (var sibling in pins.Where(p => p.TabGroupId == tabGroupId && p != currentPin))
                    sibling.SetPhysicalPosition((int)Math.Round(anchor.Value.X), (int)Math.Round(anchor.Value.Y));
            }
            if (topmost.HasValue) targetPin.SyncTopmost(topmost.Value);
        }
        finally { syncingTabWindows = false; }
        ApplyPinVisibility();
        if (targetPin.IsVisible) { targetPin.Activate(); targetPin.Focus(); Keyboard.Focus(targetPin); }
        PersistPins();
        Refresh();
    }
    private void CyclePinTab(PinWindow current, int step)
    {
        if (string.IsNullOrEmpty(current.TabGroupId)) return;
        var members = Workspace.TabGroupMembers(current.TabGroupId);
        if (members.Count < 2) return;
        var index = members.ToList().FindIndex(m => m.Id == current.Id);
        if (index < 0) index = 0;
        var nextIndex = (index + step % members.Count + members.Count) % members.Count;
        ActivatePinTab(current.TabGroupId, members[nextIndex].Id);
    }
    internal void MergePinInto(string sourceId, string targetId, int? insertIndex = null)
    {
        if (sourceId == targetId) return;
        ClearAllMergePreviews();
        var sourcePin = pins.FirstOrDefault(p => p.Id == sourceId);
        var targetPin = pins.FirstOrDefault(p => p.Id == targetId);
        if (sourcePin != null && sourcePin.InlineEditing) sourcePin.CommitInlineEdit();
        if (targetPin != null && targetPin.InlineEditing) targetPin.CommitInlineEdit();
        PersistPins();
        var anchor = targetPin?.GetPhysicalPosition();
        var targetHadTabs = targetPin?.TabBarVisible == true;
        var groupId = Workspace.MergeIntoTabGroup(sourceId, targetId, insertIndex);
        SyncTabMetadataFromWorkspace();
        syncingTabWindows = true;
        try
        {
            if (anchor.HasValue)
            {
                var dpi = targetPin != null ? System.Windows.Media.VisualTreeHelper.GetDpi(targetPin) : new DpiScale(1, 1);
                var y = targetHadTabs ? (int)Math.Round(anchor.Value.Y) : (int)Math.Round(anchor.Value.Y - PinTabBar.BarHeight * dpi.DpiScaleY);
                var x = (int)Math.Round(anchor.Value.X);
                foreach (var member in pins.Where(p => p.TabGroupId == groupId))
                {
                    if (member != targetPin) member.SetPhysicalPosition(x, y);
                    if (targetPin != null) member.SyncTopmost(targetPin.Presentation.Topmost);
                }
            }
        }
        finally { syncingTabWindows = false; }
        ApplyPinVisibility();
        PersistPins();
        Refresh();
    }
    internal void MergePinsIntoTabGroup(IEnumerable<string> ids)
    {
        ClearAllMergePreviews();
        var list = ids.Where(id => !string.IsNullOrEmpty(id)).Distinct().ToArray();
        if (list.Length < 2) return;
        foreach (var pin in pins.Where(p => list.Contains(p.Id) && p.InlineEditing)) pin.CommitInlineEdit();
        PersistPins();
        var anchorPin = pins.FirstOrDefault(p => p.Id == list[0]);
        var anchor = anchorPin?.GetPhysicalPosition();
        var hadTabs = anchorPin?.TabBarVisible == true;
        var groupId = Workspace.MergeManyIntoTabGroup(list);
        SyncTabMetadataFromWorkspace();
        syncingTabWindows = true;
        try
        {
            if (anchor.HasValue)
            {
                var dpi = anchorPin != null ? System.Windows.Media.VisualTreeHelper.GetDpi(anchorPin) : new DpiScale(1, 1);
                var y = hadTabs ? (int)Math.Round(anchor.Value.Y) : (int)Math.Round(anchor.Value.Y - PinTabBar.BarHeight * dpi.DpiScaleY);
                var x = (int)Math.Round(anchor.Value.X);
                foreach (var member in pins.Where(p => p.TabGroupId == groupId))
                {
                    if (member != anchorPin) member.SetPhysicalPosition(x, y);
                    if (anchorPin != null) member.SyncTopmost(anchorPin.Presentation.Topmost);
                }
            }
        }
        finally { syncingTabWindows = false; }
        ApplyPinVisibility();
        PersistPins();
        Refresh();
    }
    internal void ReorderPinTab(string tabGroupId, string pinId, int newIndex)
    {
        if (string.IsNullOrEmpty(tabGroupId)) return;
        Workspace.ReorderTab(tabGroupId, pinId, newIndex);
        SyncTabMetadataFromWorkspace();
        RefreshPinTabBars();
        Refresh();
    }
    internal void DetachPinTab(string pinId, PixelPoint? dropPoint = null)
    {
        ClearAllMergePreviews();
        var pin = pins.FirstOrDefault(p => p.Id == pinId);
        var oldGroup = pin?.TabGroupId ?? Workspace.Records.FirstOrDefault(p => p.Id == pinId)?.TabGroupId ?? "";
        if (string.IsNullOrEmpty(oldGroup)) return;
        var activeBefore = pins.FirstOrDefault(p => p.Id == Workspace.ActiveTabInGroup(oldGroup));
        var groupAnchor = activeBefore?.GetPhysicalPosition();
        Workspace.DetachTab(pinId);
        SyncTabMetadataFromWorkspace();
        syncingTabWindows = true;
        try
        {
            if (groupAnchor.HasValue)
                foreach (var remaining in pins.Where(p => p.TabGroupId == oldGroup))
                    remaining.SetPhysicalPosition((int)Math.Round(groupAnchor.Value.X), (int)Math.Round(groupAnchor.Value.Y));
            if (pin != null)
            {
                if (dropPoint.HasValue)
                    pin.SetPhysicalPosition((int)Math.Round(dropPoint.Value.X - 40), (int)Math.Round(dropPoint.Value.Y - 14));
                else if (groupAnchor.HasValue)
                    pin.SetPhysicalPosition((int)Math.Round(groupAnchor.Value.X + 28), (int)Math.Round(groupAnchor.Value.Y + 28));
            }
        }
        finally { syncingTabWindows = false; }
        ApplyPinVisibility();
        if (pin != null && pin.IsVisible) { pin.Activate(); pin.Focus(); Keyboard.Focus(pin); }
        PersistPins();
        Refresh();
    }
    internal void DissolvePinTabGroup(string tabGroupId)
    {
        if (string.IsNullOrEmpty(tabGroupId)) return;
        ClearAllMergePreviews();
        var members = Workspace.TabGroupMembers(tabGroupId).Select(m => m.Id).ToArray();
        var activeBefore = pins.FirstOrDefault(p => p.Id == Workspace.ActiveTabInGroup(tabGroupId));
        var anchor = activeBefore?.GetPhysicalPosition();
        Workspace.DissolveTabGroup(tabGroupId);
        SyncTabMetadataFromWorkspace();
        syncingTabWindows = true;
        try
        {
            if (anchor.HasValue)
            {
                var step = 0;
                foreach (var id in members)
                {
                    var member = pins.FirstOrDefault(p => p.Id == id);
                    if (member == null) continue;
                    member.SetPhysicalPosition((int)Math.Round(anchor.Value.X + step * 24), (int)Math.Round(anchor.Value.Y + step * 24));
                    step++;
                }
            }
        }
        finally { syncingTabWindows = false; }
        ApplyPinVisibility();
        PersistPins();
        Refresh();
    }
    internal void ClosePinTabGroup(string tabGroupId)
    {
        if (string.IsNullOrEmpty(tabGroupId)) return;
        var memberIds = Workspace.TabGroupMembers(tabGroupId).Select(m => m.Id).ToArray();
        ClosePinRecords(memberIds);
    }
    private IReadOnlyList<(string TargetId, string Label)> MergeTargetCandidates(PinWindow source)
    {
        var result = new List<(string TargetId, string Label)>();
        var seenGroups = new HashSet<string>();
        foreach (var candidate in pins)
        {
            if (candidate == source || !candidate.WantedVisible || candidate.GroupId != source.GroupId) continue;
            if (!string.IsNullOrEmpty(candidate.TabGroupId))
            {
                if (candidate.TabGroupId == source.TabGroupId || !seenGroups.Add(candidate.TabGroupId)) continue;
                var members = Workspace.TabGroupMembers(candidate.TabGroupId);
                var label = L.Format("{0}（{1} 张标签组）", candidate.Title, members.Count);
                result.Add((candidate.Id, label));
            }
            else
            {
                result.Add((candidate.Id, candidate.Title));
            }
        }
        return result;
    }
    private void PromptRenamePinTab(string id, Window owner)
    {
        var target = pins.FirstOrDefault(p => p.Id == id);
        var currentTitle = target?.Title ?? Workspace.Records.FirstOrDefault(p => p.Id == id)?.Title ?? "";
        var prompt = new TextPrompt(currentTitle) { Title = L.Get("钉图标题"), Owner = owner };
        if (prompt.ShowDialog() == true && !string.IsNullOrWhiteSpace(prompt.Value)) RenamePinRecord(id, prompt.Value);
    }
    private (PinWindow? Target, int Slot) FindMergeTarget(PinWindow? excludedPin, string? excludedTabGroup, PixelPoint cursor)
    {
        if (cursor.X == int.MinValue && cursor.Y == int.MinValue) return (null, 0);
        foreach (var candidate in pins)
        {
            if (candidate == excludedPin || !candidate.IsVisible) continue;
            if (!string.IsNullOrEmpty(excludedTabGroup) && candidate.TabGroupId == excludedTabGroup) continue;
            var hit = candidate.HitTestMergeZone(cursor);
            if (hit.Hit) return (candidate, hit.Slot);
        }
        return (null, 0);
    }
    private void UpdatePinDragMergeTarget(PinWindow dragged, PixelPoint cursor)
    {
        // 多选拖动时不触发合并，避免误操作。
        if (selectedPins.Count > 1 && selectedPins.Contains(dragged.Id)) { ClearAllMergePreviews(); return; }
        var match = FindMergeTarget(dragged, dragged.TabGroupId, cursor);
        foreach (var pin in pins)
            pin.ShowMergePreview(pin == match.Target ? match.Slot : (int?)null);
    }
    private void CompletePinDragMerge(PinWindow dragged, PixelPoint cursor)
    {
        var multi = selectedPins.Count > 1 && selectedPins.Contains(dragged.Id);
        var match = multi ? (Target: (PinWindow?)null, Slot: 0) : FindMergeTarget(dragged, dragged.TabGroupId, cursor);
        ClearAllMergePreviews();
        if (match.Target != null) MergePinInto(dragged.Id, match.Target.Id, match.Slot);
    }
    private void UpdateTabDragTarget(string draggedTabId, PixelPoint cursor)
    {
        var dragged = pins.FirstOrDefault(p => p.Id == draggedTabId);
        var match = FindMergeTarget(dragged, dragged?.TabGroupId, cursor);
        foreach (var pin in pins)
            pin.ShowMergePreview(pin == match.Target ? match.Slot : (int?)null);
    }
    private void CompleteTabDrag(string draggedTabId, PixelPoint cursor)
    {
        var dragged = pins.FirstOrDefault(p => p.Id == draggedTabId);
        var match = FindMergeTarget(dragged, dragged?.TabGroupId, cursor);
        ClearAllMergePreviews();
        if (match.Target != null) MergePinInto(draggedTabId, match.Target.Id, match.Slot);
        else DetachPinTab(draggedTabId, cursor);
    }
    private void ClearAllMergePreviews()
    {
        foreach (var pin in pins) pin.ShowMergePreview(null);
    }
    internal void RestorePinRecord(string id)
    {
        try
        {
            var record = Workspace.Restore(id); var active = pins.FirstOrDefault(p => p.Id == id);
            if (active == null) OpenPin(ImageFiles.Load(Workspace.ImagePath(id)), record, true);
            else { active.WantedVisible = true; ApplyPinVisibility(); }
            Refresh();
        }
        catch (Exception error) { Ui.Error(Window, error, L.Get("恢复钉图")); }
    }
    internal void PinManager() => new PinManagerWindow(this) { Owner = Window.IsVisible ? Window : null }.Show();
    internal void ChoosePinGroup(string id) { Workspace.SelectGroup(id); ApplyPinVisibility(); Refresh(); }
    internal void MovePinGroup(IEnumerable<string> ids, string groupId)
    {
        PersistPins(); var selected = new HashSet<string>(ids); Workspace.MoveToGroup(selected, groupId);
        foreach (var pin in pins.Where(p => selected.Contains(p.Id))) pin.GroupId = groupId;
        ApplyPinVisibility(); Refresh();
    }
    internal void DeletePinGroup(string id, bool clear)
    {
        var selected = Workspace.Records.Where(p => p.GroupId == id).Select(p => p.Id).ToArray();
        if (clear) DestroyPinRecords(selected);
        Workspace.DeleteGroup(id, clear);
        foreach (var pin in pins.Where(p => p.GroupId == id)) pin.GroupId = "default";
        ApplyPinVisibility(); Refresh();
    }
    internal void ClosePinRecords(IEnumerable<string> ids)
    {
        foreach (var id in ids.ToArray())
        {
            var active = pins.FirstOrDefault(p => p.Id == id);
            if (active != null) active.RequestClose(); else if (Workspace.Records.Any(p => p.Id == id && p.Active)) Workspace.Close(id);
        }
        Refresh();
    }
    internal void HidePinRecords(IEnumerable<string> ids, bool hide)
    {
        var selected = new HashSet<string>(ids); var records = Workspace.Records.Where(p => selected.Contains(p.Id)).ToArray();
        foreach (var record in records) record.Visible = !hide;
        Workspace.UpdateMany(records);
        foreach (var pin in pins.Where(p => selected.Contains(p.Id))) pin.WantedVisible = !hide;
        ApplyPinVisibility(); Refresh();
    }
    internal void MovePinRecords(IEnumerable<string> ids, int dx, int dy)
    {
        var selected = new HashSet<string>(ids);
        foreach (var pin in pins.Where(p => selected.Contains(p.Id) && p.CanMove)) { pin.MoveByPhysical(dx, dy); pin.Rescue(); }
        PersistPins();
    }
    internal void RescuePinRecords(IEnumerable<string> ids)
    {
        var selected = new HashSet<string>(ids); foreach (var pin in pins.Where(p => selected.Contains(p.Id))) pin.Rescue(); PersistPins();
    }
    internal void DestroyPinRecords(IEnumerable<string> ids)
    {
        var selected = ids.ToArray();
        foreach (var pin in pins.Where(p => selected.Contains(p.Id)).ToArray()) pin.CloseForDestruction();
        Workspace.Destroy(selected); Refresh();
    }
    internal void SavePinRecords(IEnumerable<string> ids, string folder)
    {
        var selected = new HashSet<string>(ids); var target = new ManagedDirectory(folder);
        foreach (var record in Workspace.Records.Where(p => selected.Contains(p.Id)))
            AtomicFile.Write(target.Resolve("DeskSnip-" + record.Id + ".png"), output => { using (var input = File.OpenRead(Workspace.ImagePath(record.Id))) input.CopyTo(output); });
    }
    internal void ConfigurePins(bool restoreOnStart, int closedLimit)
    {
        var next = Store.Settings.Clone(); next.PinRestoreOnStart = restoreOnStart; next.PinHistoryLimit = closedLimit; next.Validate();
        Workspace.Configure(restoreOnStart, closedLimit); Store.SaveSettings(next);
    }
    internal void RenamePinRecord(string id, string title)
    {
        var record = Workspace.Records.Single(p => p.Id == id); record.Title = title.Trim(); Workspace.Update(record);
        pins.FirstOrDefault(p => p.Id == id)?.Rename(record.Title);
        RefreshPinTabBars();
        Refresh();
    }
}
