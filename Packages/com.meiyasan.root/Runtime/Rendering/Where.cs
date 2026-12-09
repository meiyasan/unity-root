namespace RootView.Rendering
{
    /// <summary>
    /// Where things are, as texts say it: every "see …" in a tooltip, a note or a message names its place
    /// with one of these, so a place that moves is renamed once and no text points at what is gone.
    /// Two windows under the ROOT menu, each made of sections; the plots' canvas opens from the Viewer.
    /// </summary>
    public static class Where
    {
        /// <summary>The event shown and how it is drawn, the detector, and where events come from.</summary>
        public const string Viewer = "ROOT > Viewer";
        public const string ViewerEvents = Viewer + " > Events";
        public const string ViewerParticles = Viewer + " > Particles & hits";
        public const string ViewerPlots = Viewer + " > Plots";
        public const string ViewerFilter = Viewer + " > Filter";
        public const string ViewerStyle = Viewer + " > Style";
        public const string ViewerCamera = Viewer + " > Camera";
        public const string ViewerOutreach = Viewer + " > Outreach";
        public const string ViewerGeometry = Viewer + " > Geometry";
        public const string ViewerField = Viewer + " > Field";
        public const string ViewerMaps = Viewer + " > Maps";
        public const string ViewerEventFile = Viewer + " > Event file";
        public const string ViewerGun = Viewer + " > Gun";
        public const string ViewerGeant4 = Viewer + " > Geant4";
        public const string ViewerExperiment = Viewer + " > Experiment";

        /// <summary>Where events come from, either way: the two buttons that stay at the top of the Viewer.</summary>
        public const string ReadOrFire = Viewer + ": Read or Fire, at its top";
        /// <summary>How events play (what happens at an event's end, the clock, the slow-down): beside the Viewer's play row.</summary>
        public const string PlayingOptions = Viewer + ": the ▾ at the end of the play row";

        /// <summary>Everything written to a file: events, pictures, the geometry, settings, new scenes.</summary>
        public const string Writer = "ROOT > Writer";
        public const string WriterEvents = Writer + " > Events";
        public const string WriterPicture = Writer + " > Picture";
        public const string WriterGeometry = Writer + " > Geometry";
        public const string WriterSettings = Writer + " > Settings";
        public const string WriterScenes = Writer + " > Scenes";

        public const string BuildBridge = "ROOT > Toolchain > Build Bridge";
        public const string BuildGeant4Bridge = "ROOT > Toolchain > Build Geant4 Bridge";
        public const string ReportToConsole = "ROOT > Toolchain > Report To Console";
    }
}
