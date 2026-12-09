using System;
using System.Globalization;

namespace RootView.Physics
{
    /// <summary>
    /// How an experiment writes more than the generator's own code into each particle's generator status:
    /// which process the particle comes from, and which collision of a frame of time. One number holds them:
    ///
    ///     status = code + <see cref="ClassStep"/> × class + <see cref="SlotStep"/> × slot
    ///
    /// Class 0 is the background, itself made of bands of <see cref="BandStep"/> (one source of background
    /// each: band k is k × <see cref="BandStep"/> + code); classes 1, 2, 3… are processes of physics. A
    /// status below <see cref="BandStep"/> is the generator's own code alone, nothing said of its process.
    /// A scheme whose first class does not start at <see cref="ClassStep"/> says where it does
    /// (<see cref="FirstClassAt"/>): class c is then at <see cref="FirstClassAt"/> + <see cref="ClassStep"/> × (c − 1),
    /// and the bands of background fill the statuses below it.
    ///
    /// A status written into a 16-bit field (<see cref="Through16Bits"/>) has lost all but its low 16
    /// bits; it is recovered as the one value of the scheme it can have come from, when the generator's
    /// codes are small enough for there to be one. Nothing of any one experiment here: its event display
    /// gives its steps and names.
    /// </summary>
    [Serializable]
    public sealed class GeneratorStatusCode
    {
        /// <summary>The status from one class of process to the next; 0: the status says no process.</summary>
        public int ClassStep;
        /// <summary>The status class 1 starts at (its code 0); 0: at <see cref="ClassStep"/>, as class c is at <see cref="ClassStep"/> × c.</summary>
        public int FirstClassAt;
        /// <summary>The status from one collision of a frame to the next; 0: it says no collision.</summary>
        public int SlotStep;
        /// <summary>The status from one band of background to the next, within class 0; 0: no bands.</summary>
        public int BandStep;
        /// <summary>The largest code a generator gives a particle (below a step): what is left over once the class and band are taken out.</summary>
        public int LargestCode = 999;
        /// <summary>Codes above <see cref="LargestCode"/> a generator gives too (one generator's 999, say).</summary>
        public int[] MoreCodes = Array.Empty<int>();
        /// <summary>Whether the status went through a 16-bit field on its way into the file (and may have lost its high bits).</summary>
        public bool Through16Bits;
        /// <summary>The classes' names, by their number (0 the background); a number without one is shown as "class N".</summary>
        public string[] ClassNames = Array.Empty<string>();
        /// <summary>The background's bands' names, by their number; a band without one is shown as "background N".</summary>
        public string[] BandNames = Array.Empty<string>();

        /// <summary>What a status says of its particle.</summary>
        public struct Origin
        {
            /// <summary>The class of process: 0 the background, 1, 2… physics; -1 when the status says none.</summary>
            public int Class;
            /// <summary>The band of background (class 0); 0 when none.</summary>
            public int Band;
            /// <summary>The collision of the frame the status names; 0 when it names none.</summary>
            public int Slot;
            /// <summary>The generator's own code, once the rest is taken out.</summary>
            public int Code;
            /// <summary>Whether the status had lost its high bits and was recovered.</summary>
            public bool Recovered;

            public bool Known => Class >= 0;
            public bool IsBackground => Class == 0 && Band > 0;
        }

        /// <summary>The largest status the scheme writes without a collision (its last class's last code).</summary>
        private int LargestWithoutSlot => (ClassStep > 0 ? FirstClass + ClassStep * (Math.Max(1, (ClassNames?.Length ?? 0) - 1) - 1) : BandStep * Math.Max(1, BandNames?.Length ?? 0)) + LargestOfCodes;

        // The status class 1 starts at.
        private int FirstClass => FirstClassAt > 0 ? FirstClassAt : ClassStep;

        private int LargestOfCodes
        {
            get
            {
                int most = LargestCode;
                if (MoreCodes != null) foreach (int c in MoreCodes) most = Math.Max(most, c);
                return most;
            }
        }

        /// <summary>Whether a generator gives that code.</summary>
        private bool IsCode(int code) => code >= 0 && (code <= LargestCode || (MoreCodes != null && Array.IndexOf(MoreCodes, code) >= 0));

        /// <summary>What a status says; for a status that may have lost its high bits, the value it was recovered as.</summary>
        public Origin Decode(int status)
        {
            if (status <= 0) return new Origin { Class = -1 };
            if (!Through16Bits || status > 0xFFFF) return Split(status);
            // the one value it may have come from: of the candidates status + 65536 k up to the scheme's largest,
            // the one that leaves a code a generator gives (a wrapped value leaves hundreds), the smallest if several
            Origin best = Split(status);
            int bestCode = Plausible(best) ? best.Code : int.MaxValue;
            for (long candidate = status + 0x10000L; candidate <= LargestWithoutSlot; candidate += 0x10000L)
            {
                Origin o = Split((int)candidate);
                if (!Plausible(o) || o.Code >= bestCode) continue;
                best = o;
                best.Recovered = true;
                bestCode = o.Code;
            }
            return bestCode == int.MaxValue ? new Origin { Class = -1, Code = status } : best;
        }

        // Whether a split value is one the scheme writes: a class it names, a band it names, a small code.
        private bool Plausible(Origin o)
        {
            if (!IsCode(o.Code)) return false;
            if (o.Class < 0) return true; // the generator's own code alone
            if (o.Class > 0) return ClassNames == null || ClassNames.Length == 0 || o.Class < ClassNames.Length;
            return o.Band > 0 && (BandNames == null || BandNames.Length == 0 || o.Band <= BandNames.Length);
        }

        private Origin Split(int status)
        {
            var o = new Origin();
            int rest = status;
            if (SlotStep > 0)
            {
                o.Slot = rest / SlotStep;
                rest %= SlotStep;
            }
            int first = FirstClass;
            if (ClassStep > 0 && rest >= first)
            {
                o.Class = (rest - first) / ClassStep + 1;
                o.Code = (rest - first) % ClassStep;
                return o;
            }
            if (BandStep > 0 && rest >= BandStep)
            {
                o.Class = 0;
                o.Band = rest / BandStep;
                o.Code = rest % BandStep;
                return o;
            }
            o.Class = -1; // the generator's own code: nothing said of its process
            o.Code = rest;
            return o;
        }

        /// <summary>The name of what a status says: its process, or its band of background; empty when it says none.</summary>
        public string Name(Origin o)
        {
            if (o.Class > 0) return Named(ClassNames, o.Class, "class ");
            if (o.Class == 0) return o.Band > 0 ? Named(BandNames, o.Band - 1, "background ", o.Band) : Named(ClassNames, 0, "background");
            return string.Empty;
        }

        private static string Named(string[] names, int index, string prefix, int shown = -1)
        {
            if (names != null && index >= 0 && index < names.Length && !string.IsNullOrEmpty(names[index])) return names[index];
            return prefix.EndsWith(" ", StringComparison.Ordinal) ? prefix + (shown >= 0 ? shown : index).ToString(CultureInfo.InvariantCulture) : prefix;
        }
    }
}
