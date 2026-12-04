namespace RootView.Rendering
{
    /// <summary>
    /// Where things are, as texts say it: every "see …" in a tooltip, a note or a message names its place
    /// with one of these, so a place that moves is renamed once and no text points at what is gone.
    /// </summary>
    public static class Where
    {
        public const string Viewer = "ROOT > Viewer";
        public const string Player = Viewer + " > Player";
        public const string Physics = Viewer + " > Physics";
        public const string PhysicsSource = Physics + " > Source";
        public const string PhysicsFilter = Physics + " > Filter";
        public const string PhysicsStyle = Physics + " > Style";
        public const string Camera = Viewer + " > Camera";
        public const string Display = Viewer + " > Display";
        public const string DisplayField = Display + " > Field";
        public const string Detector = Viewer + " > Detector";
        public const string DetectorGeometry = Detector + " > Geometry";
        public const string DetectorField = Detector + " > Field";
        public const string DetectorScored = Detector + " > Scored maps";
        public const string Plot = "Window > ROOT > Plot";
        public const string BuildBridge = "ROOT > Toolchain > Build Bridge";
        public const string BuildGeant4Bridge = "ROOT > Toolchain > Build Geant4 Bridge";
    }
}
