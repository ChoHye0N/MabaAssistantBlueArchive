// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Maba.Gui.Views;

// A part of the screen that changes while the player works somewhere else. A screen reader reads it
// as one text, its AutomationProperties.Name, and is told when that text changes; how soon it speaks
// is AutomationProperties.LiveSetting. What is drawn inside is for the eye only.
public sealed class LiveRegion : ContentControl
{
    static LiveRegion()
    {
        FocusableProperty.OverrideMetadata(typeof(LiveRegion), new FrameworkPropertyMetadata(false));
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        // A peer exists only while something is listening.
        if (e.Property == AutomationProperties.NameProperty)
            UIElementAutomationPeer.FromElement(this)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private sealed class Peer : FrameworkElementAutomationPeer
    {
        public Peer(LiveRegion owner) : base(owner) { }

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
        protected override string GetClassNameCore() => nameof(LiveRegion);
        protected override bool IsContentElementCore() => true;
        protected override bool IsControlElementCore() => true;
        // The name says everything the content shows.
        protected override List<AutomationPeer>? GetChildrenCore() => null;
    }
}
