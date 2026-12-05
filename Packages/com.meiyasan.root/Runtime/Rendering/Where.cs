namespace RootView.Rendering
{
    /// <summary>
    /// Where things are, as texts say it: every "see …" in a tooltip, a note or a message names its place
    /// with one of these, so a place that moves is renamed once and no text points at what is gone.
    /// Three windows under the ROOT menu, each made of sections; and the plots'.
    /// </summary>
    public static class Where
    {
        /// <summary>What ROOT reads, as it is: the geometry, the field, an event file, scored maps; and how the detector is looked at.</summary>
        public const string Viewer = "ROOT > Viewer";
        public const string ViewerGeometry = Viewer + " > Geometry";
        public const string ViewerField = Viewer + " > Field";
        public const string ViewerEvents = Viewer + " > Events";
        public const string ViewerMaps = Viewer + " > Maps";
        public const string ViewerView = Viewer + " > View";

        /// <summary>The event shown: playing it, what of it is drawn and in which colours.</summary>
        public const string EventDisplay = "ROOT > Event Display";
        public const string EventDisplayEvent = EventDisplay + " > Event";
        public const string EventDisplayFilter = EventDisplay + " > Filter";
        public const string EventDisplayStyle = EventDisplay + " > Style";
        public const string EventDisplayOutreach = EventDisplay + " > Outreach";

        /// <summary>The particle gun and the simulation run here, with their own events.</summary>
        public const string Geant4 = "ROOT > Geant4 Viewer";
        public const string Geant4Events = Geant4 + " > Events";
        public const string Geant4Gun = Geant4 + " > Gun";
        public const string Geant4Scoring = Geant4 + " > Scoring";
        public const string Geant4Simulation = Geant4 + " > Simulation";

        /// <summary>The experiment's own display: its files, its reconstruction.</summary>
        public const string EventDisplaySetup = EventDisplay + " > Setup";
        public const string NewExperimentScene = "ROOT > Experiments > New Experiment Scene…";

        public const string Plot = "ROOT > Plot";
        public const string BuildBridge = "ROOT > Toolchain > Build Bridge";
        public const string BuildGeant4Bridge = "ROOT > Toolchain > Build Geant4 Bridge";

        /// <summary>Where events come from, either way.</summary>
        public const string EventSources = ViewerEvents + " or " + Geant4;
    }
}
