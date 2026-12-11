using System;
using RootView.Physics;
using RootView.Plots;
using RootView.Rendering;
using UnityEngine;

namespace RootView.EditorTools
{
    /// <summary>
    /// The plots as the ROOT Viewer's Plots section draws them: the variables above a canvas of a fixed height
    /// with every plot on it, the canvas window a button away. One for the editor's session
    /// (<see cref="HostedPages"/>), keeping its list's choices and heights across script reloads.
    /// </summary>
    public sealed class PlotsPage : HostedPage
    {
        [SerializeField] private PlotsView.Kept kept = new PlotsView.Kept();
        [NonSerialized] private PlotsView view;
        private PlotsView View => view ?? (view = new PlotsView(kept, Repaint, null));

        /// <summary>The page; <paramref name="hosted"/>: in the Viewer's narrow room, every plot on it.</summary>
        public void DrawContent(bool hosted) => View.DrawContent(hosted);

        /// <summary>The painter a plot is drawn with here: for checking a drawing over MCP.</summary>
        public PlotPainter PainterOf(LiveHistogram plot) => View.PainterOf(plot);

        /// <summary>The stage the variables are listed for, and their ticks, for checking over MCP.</summary>
        public Stage ListStage => View.ListStage;
        public void Tick(ItemKind kind, Stage stage, string quantity, bool on) => View.Tick(kind, stage, quantity, on);
    }
}
