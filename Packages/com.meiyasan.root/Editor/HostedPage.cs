using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// What a page that RootView's windows, the Inspector's panels and the Scene view's draw is made of: its
    /// code and what it keeps (filters, scrolls, foldouts, events picked) — one of each kind for the editor's
    /// session (<see cref="HostedPages"/>), never a window itself. (Pages were once windows that were never
    /// shown; Unity takes any window without a place of its own for a broken one, and maximizing a view
    /// failed while they were about.) Hidden and never saved, it outlives a script reload with what it keeps.
    /// </summary>
    public abstract class HostedPage : ScriptableObject
    {
        /// <summary>Asks what draws the page to draw it again: the windows of RootView.</summary>
        public void Repaint() => RootViewWindow.RepaintAll();
    }
}
