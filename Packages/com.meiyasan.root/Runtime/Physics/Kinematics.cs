using System;
using System.Collections.Generic;
using System.Globalization;

namespace RootView.Physics
{
    /// <summary>
    /// The true kinematics of a lepton–hadron collision (deep inelastic scattering), from the generator's
    /// record of the event: its two beams and the lepton that comes out. Q², Bjorken x, the inelasticity y,
    /// W, whether the exchange was neutral (the lepton comes out as itself) or charged (as its neutrino),
    /// and whether the hadron came out whole (exclusive or diffractive scattering). Lorentz invariants,
    /// so a crossing angle between the beams changes nothing.
    ///
    /// The beams are the generator's particles that come from none and do not reach the final state (a
    /// charged lepton, and a hadron or nucleus); the lepton coming out is the final-state lepton of the
    /// beam's flavour, or its neutrino, that the record shows coming from the beam, else the most
    /// energetic of them. No beams (a particle gun), no kinematics. Nothing of any one experiment here:
    /// which of its classes of physics a collision can be is the experiment's to say (<see cref="ClassesOf"/>).
    /// </summary>
    public sealed class Kinematics
    {
        /// <summary>The particles: the lepton beam, the hadron beam, the lepton coming out (indices in the event).</summary>
        public int LeptonBeam = -1, HadronBeam = -1, Scattered = -1;
        public int LeptonPdg, HadronPdg;
        /// <summary>The beams' energies, GeV (the hadron's per nucleon for a nucleus).</summary>
        public double LeptonEnergy, HadronEnergy;
        /// <summary>A nucleus's nucleons (1 for a proton or neutron).</summary>
        public int Nucleons = 1;
        /// <summary>True for a charged-current exchange: the lepton came out as its neutrino.</summary>
        public bool ChargedCurrent;
        /// <summary>True when the hadron came out whole, with most of its energy: exclusive or diffractive scattering.</summary>
        public bool HadronWhole;
        /// <summary>Q², GeV²; Bjorken x; inelasticity y; W, GeV (per nucleon).</summary>
        public double Q2, X, Y, W;

        /// <summary>Below this Q² (GeV²) the photon exchanged is quasi-real: photoproduction.</summary>
        public const double PhotoproductionQ2 = 1;
        /// <summary>The share of its energy a hadron keeps to be taken as come out whole.</summary>
        public const double WholeShare = 0.9;

        /// <summary>The experiment's classes of physics a collision of these kinematics can be (its event display's), or null.</summary>
        public static Func<Kinematics, IReadOnlyList<string>> ClassesOf;

        /// <summary>"neutral-current DIS", "charged-current DIS", "photoproduction", "exclusive or diffractive scattering"…</summary>
        public string ProcessName
        {
            get
            {
                bool photo = Q2 < PhotoproductionQ2;
                if (HadronWhole) return photo ? "exclusive or diffractive photoproduction" : "exclusive or diffractive scattering";
                if (ChargedCurrent) return "charged-current DIS";
                return photo ? "photoproduction" : "neutral-current DIS";
            }
        }

        /// <summary>
        /// The process in a word or two, for a name in a list where every letter counts: "NC DIS", "CC DIS", "γp"
        /// (photoproduction), "excl./diffr." (the hadron come out whole), "excl./diffr. γp".
        /// </summary>
        public string ShortName
        {
            get
            {
                bool photo = Q2 < PhotoproductionQ2;
                if (HadronWhole) return photo ? "excl./diffr. γp" : "excl./diffr.";
                if (ChargedCurrent) return "CC DIS";
                return photo ? "γp" : "NC DIS";
            }
        }

        /// <summary>The process and the experiment's classes it can be: "neutral-current DIS (ncdisq1 or ncdisq10)".</summary>
        public string Description
        {
            get
            {
                IReadOnlyList<string> classes = Classes;
                return classes.Count == 0 ? ProcessName : ProcessName + " (" + string.Join(" or ", classes) + ")";
            }
        }

        /// <summary>"Q² = 7.4 GeV²  ·  x = 0.0021  ·  y = 0.37".</summary>
        public string Line => "Q² = " + Number(Q2) + " GeV²  ·  x = " + Number(X) + "  ·  y = " + Number(Y);

        /// <summary>"e⁻ 10 GeV × p 100 GeV" (a nucleus's energy per nucleon: "Au 100 GeV/u").</summary>
        public string Beams => LeptonName(LeptonPdg) + " " + Energy(LeptonEnergy) + " GeV × " + HadronName(HadronPdg) + " " + Energy(HadronEnergy) + (Nucleons > 1 ? " GeV/u" : " GeV");

        /// <summary>The experiment's classes this collision can be (<see cref="ClassesOf"/>); empty if it says none.</summary>
        public IReadOnlyList<string> Classes => ClassesOf?.Invoke(this) ?? Array.Empty<string>();

        private static Event lastEvent;
        private static Kinematics last;

        /// <summary>The kinematics of an event; null if its generator's record holds no lepton–hadron collision. Kept for the last event asked about.</summary>
        public static Kinematics Of(Event e)
        {
            if (ReferenceEquals(e, lastEvent)) return last;
            lastEvent = e;
            return last = Compute(e);
        }

        /// <summary>The kinematics of an event, worked out afresh; null without a lepton–hadron collision. What was merged into the event from another source (background) has no part in it.</summary>
        public static Kinematics Compute(Event e) => Compute(e, null, null);

        /// <summary>
        /// The kinematics of an event as <see cref="Compute(Event)"/> works them out, each particle's status and source taken
        /// from those given (null: the event's own) where a scheme of statuses says them, the event left as it is
        /// (<see cref="Truth.ProcessesOf(Event, GeneratorStatusCode, out Kinematics)"/>).
        /// </summary>
        internal static Kinematics Compute(Event e, ParticleStatus[] statuses, byte[] sources)
        {
            if (e == null || e.IsEmpty) return null;
            ParticleTable p = e.Particles;
            bool Final(int i) => (statuses != null && i < statuses.Length ? statuses[i] : p.Status[i]) == ParticleStatus.Primary;
            bool Merged(int i) => sources != null && i < sources.Length ? sources[i] > 0 : p.IsBackground(i);
            int lepton = -1, hadron = -1;
            for (int i = 0; i < p.Count; i++)
            {
                if (p.Stage[i] != Stage.Generator || p.Parent[i] >= 0 || Final(i) || Merged(i)) continue;
                int a = Math.Abs(p.Pdg[i]);
                if ((a == 11 || a == 13) && (lepton < 0 || Energy(p, i) > Energy(p, lepton))) lepton = i;
                else if (IsHadronBeam(p.Pdg[i]) && (hadron < 0 || Energy(p, i) > Energy(p, hadron))) hadron = i;
            }
            if (lepton < 0 || hadron < 0) return null;

            // the lepton coming out: of the beam's flavour (neutral current) or its neutrino (charged current)
            int same = p.Pdg[lepton], neutrino = Math.Sign(same) * (Math.Abs(same) + 1);
            int scattered = -1;
            bool fromBeam = false;
            for (int i = 0; i < p.Count; i++)
            {
                if (p.Stage[i] != Stage.Generator || !Final(i) || Merged(i) || (p.Pdg[i] != same && p.Pdg[i] != neutrino)) continue;
                bool descends = Descends(p, i, lepton);
                if (scattered < 0 || (descends && !fromBeam) || (descends == fromBeam && Energy(p, i) > Energy(p, scattered)))
                {
                    scattered = i;
                    fromBeam = descends;
                }
            }
            if (scattered < 0) return null;

            // the hadron come out whole: the beam's own particle, in the final state, with most of its energy
            bool whole = false;
            double beamEnergy = Energy(p, hadron);
            for (int i = 0; i < p.Count && !whole; i++)
                whole = p.Stage[i] == Stage.Generator && Final(i) && !Merged(i) && p.Pdg[i] == p.Pdg[hadron] && Energy(p, i) >= WholeShare * beamEnergy;

            int nucleons = NucleonsOf(p.Pdg[hadron]);
            double[] k = Four(p, lepton), kOut = Four(p, scattered), P = Four(p, hadron);
            for (int c = 0; c < 4; c++) P[c] /= nucleons; // per nucleon
            double[] q = { k[0] - kOut[0], k[1] - kOut[1], k[2] - kOut[2], k[3] - kOut[3] };
            double q2 = -Dot(q, q), pq = Dot(P, q), pk = Dot(P, k);
            if (!(q2 > 0) || !(pq > 0) || !(pk > 0)) return null;
            double w2 = Dot(P, P) + 2 * pq - q2;
            return new Kinematics
            {
                LeptonBeam = lepton, HadronBeam = hadron, Scattered = scattered,
                LeptonPdg = p.Pdg[lepton], HadronPdg = p.Pdg[hadron], Nucleons = nucleons,
                LeptonEnergy = k[0], HadronEnergy = P[0],
                ChargedCurrent = p.Pdg[scattered] == neutrino, HadronWhole = whole,
                Q2 = q2, X = q2 / (2 * pq), Y = pq / pk, W = Math.Sqrt(Math.Max(0, w2)),
            };
        }

        // Whether a particle comes from another, through the record's parents.
        private static bool Descends(ParticleTable p, int i, int ancestor)
        {
            for (int at = p.Parent[i], guard = 0; at >= 0 && at < p.Count && guard < 256; at = p.Parent[at], guard++)
                if (at == ancestor) return true;
            return false;
        }

        // A proton, an antiproton, a neutron, or a nucleus.
        private static bool IsHadronBeam(int pdg) => pdg == 2212 || pdg == -2212 || pdg == 2112 || NuclearCode.IsNucleus(pdg);

        private static int NucleonsOf(int pdg) => NuclearCode.Split(pdg, out _, out int a, out _) ? Math.Max(1, a) : 1;

        private static double Energy(ParticleTable p, int i)
        {
            Vec3 m = p.Momentum[i];
            return Math.Sqrt(m.X * m.X + m.Y * m.Y + m.Z * m.Z + p.Mass[i] * p.Mass[i]);
        }

        private static double[] Four(ParticleTable p, int i) => new[] { Energy(p, i), p.Momentum[i].X, p.Momentum[i].Y, p.Momentum[i].Z };

        private static double Dot(double[] a, double[] b) => a[0] * b[0] - a[1] * b[1] - a[2] * b[2] - a[3] * b[3];

        /// <summary>A number with two or three figures that mean something: 7.4, 230, 0.0021, 3.4 × 10⁻⁵.</summary>
        public static string Number(double v)
        {
            if (double.IsNaN(v)) return "?";
            double a = Math.Abs(v);
            if (a == 0) return "0";
            if (a >= 1e5 || a < 1e-3)
            {
                int exponent = (int)Math.Floor(Math.Log10(a));
                double mantissa = v / Math.Pow(10, exponent);
                return mantissa.ToString("0.#", CultureInfo.InvariantCulture) + " × 10" + Superscript(exponent);
            }
            if (a >= 100) return v.ToString("0", CultureInfo.InvariantCulture);
            return v.ToString(a >= 10 ? "0.#" : "0.##" + (a < 0.1 ? "##" : ""), CultureInfo.InvariantCulture).TrimEnd();
        }

        /// <summary>
        /// A number in two figures at most, for a name in a list: 7.5, 1.1, 50, 230, 0.52, 0.011; beyond 10⁵ or under
        /// 10⁻³ as <see cref="Number"/> writes it. (The figures beyond the second are in the tooltip, with <see cref="Line"/>.)
        /// </summary>
        public static string Brief(double v)
        {
            if (double.IsNaN(v)) return "?";
            double a = Math.Abs(v);
            if (a == 0) return "0";
            if (a >= 1e5 || a < 1e-3) return Number(v);
            if (a >= 10) return v.ToString("0", CultureInfo.InvariantCulture);
            if (a >= 1) return v.ToString("0.#", CultureInfo.InvariantCulture);
            // under 1: as many decimals as two figures take (0.52, 0.011)
            int decimals = 1 - (int)Math.Floor(Math.Log10(a));
            return v.ToString("0." + new string('#', decimals), CultureInfo.InvariantCulture);
        }

        private static string Superscript(int n)
        {
            const string digits = "⁰¹²³⁴⁵⁶⁷⁸⁹";
            string s = Math.Abs(n).ToString(CultureInfo.InvariantCulture);
            var b = new System.Text.StringBuilder(n < 0 ? "⁻" : "");
            foreach (char c in s) b.Append(digits[c - '0']);
            return b.ToString();
        }

        private static string Energy(double e) => e >= 10 ? e.ToString("0", CultureInfo.InvariantCulture) : e.ToString("0.#", CultureInfo.InvariantCulture);

        private static string LeptonName(int pdg)
        {
            switch (pdg)
            {
                case 11: return "e⁻";
                case -11: return "e⁺";
                case 13: return "μ⁻";
                case -13: return "μ⁺";
                default: return "lepton";
            }
        }

        private static string HadronName(int pdg)
        {
            switch (pdg)
            {
                case 2212: return "p";
                case -2212: return "p̄";
                case 2112: return "n";
                default: return NuclearCode.Name(pdg) ?? "hadron";
            }
        }
    }
}
