using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace RootView.Rendering
{
    /// <summary>
    /// Marks a field of an <see cref="EventDisplay"/> as a file the experiment's display needs: the
    /// Inspector shows it with its state (there, missing) and a button to choose it.
    /// </summary>
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class EventInputAttribute : PropertyAttribute
    {
        /// <summary>The name shown before the file.</summary>
        public readonly string Label;
        /// <summary>Without it the display has nothing to show.</summary>
        public bool Required;
        /// <summary>The extension a file chooser offers ("root"); empty: any. A folder is chosen with "/".</summary>
        public string Extension = "root";
        /// <summary>The placeholder that stands for the file's full path in the reconstruction's command ("noise": {noise}); empty: none.</summary>
        public string Placeholder;

        public EventInputAttribute(string label) => Label = label;
    }

    /// <summary>
    /// Names a setting of an <see cref="EventDisplay"/> as its row shows it, with its unit in brackets
    /// ("Frame (ns)"); a setting without it shows its field's own name.
    /// </summary>
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class EventSettingAttribute : Attribute
    {
        /// <summary>The name shown before the value.</summary>
        public readonly string Label;
        /// <summary>
        /// The file (the name of a field marked <see cref="EventInputAttribute"/>) without which this setting
        /// is not used: its row is greyed while that file is not set. Empty: always used.
        /// </summary>
        public string UsedWith;
        /// <summary>The placeholder that stands for the setting's value in the reconstruction's command ("frame": {frame}); empty: none.</summary>
        public string Placeholder;
        /// <summary>
        /// The value goes into the command as it is written: shell text that may hold several words (options
        /// of the experiment's programs, say), the {names} in it filled in. Else it goes in as one word, quoted.
        /// </summary>
        public bool AsWritten;

        public EventSettingAttribute(string label) => Label = label;
    }

    /// <summary>Where a variable of the reconstruction's command takes its value from.</summary>
    public enum CommandVariableKind
    {
        /// <summary>Worked out by the display: a file's full path, how many events are read, the project's folder.</summary>
        Computed,
        /// <summary>One of the experiment's settings (<see cref="EventSettingAttribute.Placeholder"/>), set by the user.</summary>
        Setting,
        /// <summary>One the user added, its name and its value kept with the setup.</summary>
        Yours,
    }

    /// <summary>A variable of the reconstruction's command, written {name} in it: a row of the table of variables.</summary>
    public sealed class CommandVariable
    {
        /// <summary>The name, as written between the braces.</summary>
        public string Name;
        /// <summary>The name the experiment gives a setting, with its unit in brackets ("Frame (ns)"); null for the others.</summary>
        public string Label;
        /// <summary>The value as set: a file's full path, a number written with a point, text.</summary>
        public string Value = string.Empty;
        public CommandVariableKind Kind;
        /// <summary>Put in as written (shell text, several words), the {names} in it filled in; else as one word, quoted.</summary>
        public bool AsWritten;
        /// <summary>Where the value comes from, for the user.</summary>
        public string From = string.Empty;
        /// <summary>The field a setting is kept in; null for the others.</summary>
        public string Field;
        /// <summary>Whether the value counts now: a setting does not while the file it goes with is not set.</summary>
        public bool Used = true;
        /// <summary>What is wrong with it: a name that cannot be, a value whose {names} cannot be filled in. Null: nothing.</summary>
        public string Problem;
        /// <summary>Whether its name is one the command can use (a variable of the user's can have one that is not).</summary>
        public bool Named = true;

        /// <summary>A variable the display works out, with where its value comes from.</summary>
        public static CommandVariable Computed(string name, string value, string from) =>
            new CommandVariable { Name = name, Value = value ?? string.Empty, Kind = CommandVariableKind.Computed, From = from ?? string.Empty };
    }

    /// <summary>A stretch of a command's text: where a variable is written in a template, or what its value came to in the line.</summary>
    public readonly struct CommandSpan
    {
        /// <summary>The first character, counted from the text's start.</summary>
        public readonly int Start;
        /// <summary>How many characters.</summary>
        public readonly int Length;
        /// <summary>The variable's name, as written between the braces.</summary>
        public readonly string Name;

        public CommandSpan(int start, int length, string name)
        {
            Start = start;
            Length = length;
            Name = name;
        }

        public override string ToString() => $"{Name}@{Start}+{Length}";
    }

    /// <summary>
    /// The command line an experiment's display runs to make a file of events (its reconstruction), as a
    /// terminal of the user's runs it: through the user's own shell, in the project's folder.
    /// </summary>
    public sealed class EventDisplayCommand
    {
        /// <summary>The line as written, with its placeholders ("{input}").</summary>
        public string Template;
        /// <summary>The line the shell runs: each placeholder replaced by its value, quoted. Null when it cannot be made (<see cref="Problem"/>).</summary>
        public string Line;
        /// <summary>Why there is no <see cref="Line"/>: a placeholder that is unknown or has no value.</summary>
        public string Problem;
        /// <summary>What each variable came to in <see cref="Line"/>, in its order; empty values have none.</summary>
        public List<CommandSpan> Filled = new List<CommandSpan>();
        /// <summary>The folder the line runs in.</summary>
        public string WorkingDirectory;
        /// <summary>The file of events the line writes, read when it ends well.</summary>
        public string Output;
        /// <summary>What is going on, in a line for the user ("Reconstructing 10 events of …").</summary>
        public string Says;
        /// <summary>After this long the line is stopped.</summary>
        public int TimeoutSeconds = 3600;
    }

    /// <summary>
    /// A command line with placeholders ("{input}"), made into the line a POSIX shell (bash, zsh) runs:
    /// each placeholder replaced by its value as one word, quoted where the shell would read something
    /// into it, or, for a value that is shell text, by that text as written (its own placeholders filled
    /// in by the same rules). A placeholder written within quotes of its own ("{input}", '{input}') is
    /// taken with them, and its value goes in as one word whichever it is (a shell text of several words
    /// quoted whole). One within the quotes of a longer word ("{project}/geo.xml") goes in without quotes
    /// of its own: within "…" with \ " $ ` escaped, within '…' between the quote closed and opened again.
    /// "${NAME}" is the shell's own and stays as it is. Lines continued with a backslash are
    /// one line to the shell, and to this.
    /// </summary>
    public static class CommandTemplate
    {
        private const string Name = "[A-Za-z_][A-Za-z0-9_]*";
        private static readonly Regex Placeholder = new Regex(
            "(?<q>[\"'])\\{(?<name>" + Name + ")\\}\\k<q>|(?<!\\$)\\{(?<name>" + Name + ")\\}", RegexOptions.CultureInvariant);
        private static readonly Regex NameRule = new Regex("^" + Name + "$", RegexOptions.CultureInvariant);
        // what a shell reads as it is (no "=" first: zsh expands "=name" into a program's path)
        private static readonly Regex Plain = new Regex(@"^[A-Za-z0-9_@%+:,./-][A-Za-z0-9_@%+=:,./-]*$", RegexOptions.CultureInvariant);

        /// <summary>A value as one word of a POSIX shell: as it is when nothing in it means anything to the shell, else in single quotes.</summary>
        public static string Quote(string value)
        {
            if (string.IsNullOrEmpty(value)) return "''";
            return Plain.IsMatch(value) ? value : "'" + value.Replace("'", "'\\''") + "'";
        }

        /// <summary>Whether a name can be a placeholder's: letters, digits and _, not starting with a digit.</summary>
        public static bool IsName(string name) => !string.IsNullOrEmpty(name) && NameRule.IsMatch(name);

        /// <summary>The placeholders a line uses, in their order, each once.</summary>
        public static List<string> Used(string template)
        {
            var names = new List<string>();
            if (string.IsNullOrEmpty(template)) return names;
            foreach (Match match in Placeholder.Matches(template))
            {
                string name = match.Groups["name"].Value;
                if (!names.Exists(one => string.Equals(one, name, StringComparison.OrdinalIgnoreCase))) names.Add(name);
            }
            return names;
        }

        /// <summary>
        /// The line with each placeholder replaced by its value, quoted. Null when there is no line, or a
        /// placeholder is not among <paramref name="values"/> or has no value; <paramref name="problem"/> then says which.
        /// </summary>
        public static string Expand(string template, IReadOnlyDictionary<string, string> values, out string problem) =>
            Expand(template, values, null, out problem);

        /// <summary>
        /// The line with each placeholder replaced: a value of <paramref name="values"/> as one word, quoted;
        /// one of <paramref name="asWritten"/> as it is written (shell text, on one line: several words), the
        /// placeholders in it replaced in turn by the same rules; an empty one is nothing. Null when there is no
        /// line, or a placeholder is unknown, has no value, or comes back to itself through others;
        /// <paramref name="problem"/> then says which.
        /// </summary>
        public static string Expand(string template, IReadOnlyDictionary<string, string> values, IReadOnlyDictionary<string, string> asWritten, out string problem) =>
            Expand(template, values, asWritten, null, out problem);

        /// <summary>
        /// The line as <see cref="Expand(string, IReadOnlyDictionary{string, string}, IReadOnlyDictionary{string, string}, out string)"/>
        /// makes it, and in <paramref name="filled"/> (when given) where each placeholder's value stands in it, in
        /// the line's order: the value as it went in, quotes included; a shell text whole, its own placeholders within it.
        /// </summary>
        public static string Expand(string template, IReadOnlyDictionary<string, string> values, IReadOnlyDictionary<string, string> asWritten, List<CommandSpan> filled, out string problem)
        {
            filled?.Clear();
            if (string.IsNullOrWhiteSpace(template))
            {
                problem = "There is no command.";
                return null;
            }
            string line = Fill(template, values, asWritten, new List<string>(), out problem, filled);
            if (line == null) filled?.Clear();
            return line;
        }

        /// <summary>Where each placeholder is written in a template, quotes of its own included, in its order.</summary>
        public static List<CommandSpan> Written(string template)
        {
            var spans = new List<CommandSpan>();
            if (string.IsNullOrEmpty(template)) return spans;
            foreach (Match match in Placeholder.Matches(template))
                spans.Add(new CommandSpan(match.Index, match.Length, match.Groups["name"].Value));
            return spans;
        }

        /// <summary>What a placeholder of shell text comes to, its own placeholders filled in; null when it cannot (<paramref name="problem"/>).</summary>
        public static string ExpandValue(string name, IReadOnlyDictionary<string, string> values, IReadOnlyDictionary<string, string> asWritten, out string problem) =>
            Fill("{" + name + "}", values, asWritten, new List<string>(), out problem);

        // The placeholders of a text replaced; within: the shell texts being filled in, outermost first.
        private static string Fill(string text, IReadOnlyDictionary<string, string> values, IReadOnlyDictionary<string, string> asWritten, List<string> within, out string problem, List<CommandSpan> spans = null)
        {
            problem = null;
            var filled = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string where = within.Count > 0 ? $" (in {{{within[within.Count - 1]}}})" : string.Empty;
            foreach (string name in Used(text))
            {
                if (asWritten != null && asWritten.TryGetValue(name, out string written))
                {
                    int at = within.FindIndex(one => string.Equals(one, name, StringComparison.OrdinalIgnoreCase));
                    if (at >= 0)
                    {
                        var round = new List<string>();
                        for (int i = at; i < within.Count; i++) round.Add("{" + within[i] + "}");
                        round.Add("{" + name + "}");
                        problem = $"{{{name}}} comes back to itself: {string.Join(" → ", round)}.";
                        return null;
                    }
                    within.Add(name);
                    string inner = Fill(OneLine(written), values, asWritten, within, out problem);
                    within.RemoveAt(within.Count - 1);
                    if (inner == null) return null;
                    filled[name] = inner;
                }
                else if (values.TryGetValue(name, out string value))
                {
                    if (string.IsNullOrEmpty(value))
                    {
                        problem = $"{{{name}}}{where} has no value: set it above, or take it out of the command.";
                        return null;
                    }
                    filled[name] = Quote(value);
                }
                else
                {
                    var known = new List<string>();
                    foreach (string one in values.Keys) known.Add("{" + one + "}");
                    if (asWritten != null) foreach (string one in asWritten.Keys) known.Add("{" + one + "}");
                    problem = $"{{{name}}}{where} is not a variable of this command. It knows {string.Join(" ", known)}.";
                    return null;
                }
            }
            // the matches come in the text's order: each value stands where its placeholder was, moved by what came before
            int moved = 0;
            char[] quotes = QuotesAt(text);
            return Placeholder.Replace(text, match =>
            {
                string name = match.Groups["name"].Value;
                string value = filled[name];
                bool shellText = asWritten != null && asWritten.ContainsKey(name);
                char within = match.Groups["q"].Success ? '\0' : quotes[match.Index];
                string put;
                if (within == '"')
                {
                    // within "…" of a longer word ("{project}/geo.xml"): the value as it is, what the shell
                    // reads there escaped, no quotes of its own
                    string plain = shellText ? value : values.TryGetValue(name, out string raw) ? raw : value;
                    put = InDoubleQuotes(plain);
                }
                else if (within == '\'')
                {
                    // within '…': the quote closed, the value quoted, the quote opened again
                    string plain = shellText ? value : values.TryGetValue(name, out string raw) ? raw : value;
                    put = "'" + Quote(plain) + "'";
                }
                else
                {
                    // a value is one word, quoted already; a shell text in quotes of its own is made one:
                    // as it is when it is one already ('/a b'.log), else quoted whole
                    bool quoted = match.Groups["q"].Success && shellText;
                    put = quoted && Words(value).Count != 1 ? Quote(value) : value;
                }
                if (spans != null && put.Length > 0) spans.Add(new CommandSpan(match.Index + moved, put.Length, name));
                moved += put.Length - match.Length;
                return put;
            });
        }

        // For each character of a line, the quote it stands within: '"', '\'' or '\0' for none.
        private static char[] QuotesAt(string text)
        {
            var at = new char[text.Length + 1];
            char within = '\0';
            for (int i = 0; i < text.Length; i++)
            {
                at[i] = within;
                char c = text[i];
                if (within == '\'')
                {
                    if (c == '\'') within = '\0';
                }
                else if (c == '\\' && i + 1 < text.Length)
                {
                    at[++i] = within;
                }
                else if (within == '"')
                {
                    if (c == '"') within = '\0';
                }
                else if (c == '"' || c == '\'') within = c;
            }
            at[text.Length] = within;
            return at;
        }

        // A value within "…": what the shell reads there (\ " $ `) escaped with a backslash.
        private static string InDoubleQuotes(string value)
        {
            var text = new StringBuilder(value.Length + 8);
            foreach (char c in value)
            {
                if (c == '\\' || c == '"' || c == '$' || c == '`') text.Append('\\');
                text.Append(c);
            }
            return text.ToString();
        }

        private static string OneLine(string text) =>
            (text ?? string.Empty).Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ').Trim();

        /// <summary>
        /// A program and its options laid out one a line, each line but the last continued (a backslash at its
        /// end) and the options indented: the shell reads them as one line.
        /// </summary>
        public static string Continued(string program, IEnumerable<string> options)
        {
            var text = new StringBuilder(program);
            foreach (string option in options) text.Append(" \\\n  ").Append(option);
            return text.ToString();
        }

        // A physical line of a command: its words (quotes kept, a comment at its end left out), and
        // whether it is continued (a backslash before its end, after a space).
        private sealed class Scanned
        {
            public readonly List<string> Words = new List<string>();
            public bool Continued;
        }

        // A command line cut into its lines and words as a POSIX shell cuts it: quotes and escapes kept in
        // their words, a newline within quotes part of its word.
        private static List<Scanned> Scan(string line)
        {
            line = (line ?? string.Empty).Replace("\r\n", "\n");
            var lines = new List<Scanned>();
            var current = new Scanned();
            var word = new StringBuilder();
            char quote = '\0';
            int n = line.Length, i = 0;
            int PastBlanks(int from)
            {
                int to = from;
                while (to < n && (line[to] == ' ' || line[to] == '\t')) to++;
                return to;
            }
            void EndWord()
            {
                if (word.Length == 0) return;
                current.Words.Add(word.ToString());
                word.Clear();
            }
            void EndLine()
            {
                EndWord();
                lines.Add(current);
                current = new Scanned();
            }
            i = PastBlanks(0);
            for (; i < n; i++)
            {
                char c = line[i];
                if (quote == '\'')
                {
                    word.Append(c);
                    if (c == '\'') quote = '\0';
                    continue;
                }
                if (quote == '"')
                {
                    word.Append(c);
                    if (c == '\\' && i + 1 < n) word.Append(line[++i]);
                    else if (c == '"') quote = '\0';
                    continue;
                }
                if (c == '\\' && i + 1 < n && line[i + 1] == '\n' && word.Length == 0)
                {
                    current.Continued = true;
                    EndLine();
                    i = PastBlanks(i + 2) - 1;
                    continue;
                }
                if (c == '\\' && i + 1 < n)
                {
                    word.Append(c).Append(line[++i]);
                    continue;
                }
                if (c == '\'' || c == '"')
                {
                    quote = c;
                    word.Append(c);
                    continue;
                }
                if (c == '#' && word.Length == 0)
                {
                    int end = line.IndexOf('\n', i);
                    if (end < 0) end = n;
                    i = end - 1;
                    continue;
                }
                if (c == ' ' || c == '\t')
                {
                    EndWord();
                    continue;
                }
                if (c == '\n')
                {
                    EndLine();
                    i = PastBlanks(i + 1) - 1;
                    continue;
                }
                word.Append(c);
            }
            EndWord();
            lines.Add(current);
            return lines;
        }

        /// <summary>
        /// A command line's words as the shell reads them (quotes kept): lines continued with a backslash, or
        /// after an operator that asks for more (&amp;&amp;, ||, |), are one line; the end of a command is the word "\n".
        /// </summary>
        public static List<string> Words(string line)
        {
            var words = new List<string>();
            foreach (Scanned one in Scan(line))
            {
                words.AddRange(one.Words);
                if (one.Continued || words.Count == 0) continue;
                string last = words[words.Count - 1];
                if (last != "&&" && last != "||" && last != "|" && last != "\n") words.Add("\n");
            }
            while (words.Count > 0 && words[words.Count - 1] == "\n") words.RemoveAt(words.Count - 1);
            return words;
        }

        /// <summary>Whether two command lines are the same command but for how they are laid out: spaces, lines, continuations.</summary>
        public static bool SameWords(string a, string b)
        {
            List<string> one = Words(a), other = Words(b);
            if (one.Count != other.Count) return false;
            for (int i = 0; i < one.Count; i++)
                if (one[i] != other[i]) return false;
            return true;
        }
    }

    /// <summary>
    /// An experiment's event display: the contract every experiment adapts. The package draws events of
    /// any experiment — generated, simulated, reconstructed — and knows none; a class of the project
    /// (Assets/EIC/, Assets/ATLAS/…) says, for its experiment, which files are to be provided and the
    /// command line of its own reconstruction, which the user sees, changes and can run in a terminal of
    /// their own. Put beside the scene's <see cref="ExperimentScene"/>, which always
    /// gives the geometry and the field; its Inspector lists what is to be loaded, shows the file and runs the reconstruction.
    /// </summary>
    [RequireComponent(typeof(ExperimentScene))]
    [DisallowMultipleComponent]
    [ExecuteAlways]
    public abstract class EventDisplay : MonoBehaviour
    {
        /// <summary>The experiment's name ("EIC").</summary>
        public abstract string Experiment { get; }

        /// <summary>The display's name, as its Inspector heads it.</summary>
        public virtual string Title => Experiment + " Event Display";

        /// <summary>The file of events shown as it is: generation, simulation and whatever else it holds.</summary>
        public abstract string EventFile { get; }

        /// <summary>
        /// A file of generated collisions (podio: the generator's particles, beams among them) that the
        /// particle gun fires from in this experiment's scene: each Fire one of its collisions, simulated
        /// here. Relative to the project, or a full path; null or empty: the gun fires single particles.
        /// </summary>
        public virtual string CollisionFile => null;

        /// <summary>How many events of a file are read at once.</summary>
        public virtual int Events => GetComponent<ExperimentScene>() is ExperimentScene scene ? Mathf.Max(1, scene.EventsToRead) : 10;

        /// <summary>
        /// The experiment's reconstruction as a command line, as one types it in a terminal where the
        /// experiment's programs are found, with placeholders for what changes (<see cref="Variables"/>):
        /// "{input}" for the event file, "{output}" for the file to write. It may follow the display's
        /// settings (with a file of noise, another line). Laid out one option a line reads best
        /// (<see cref="CommandTemplate.Continued"/>). What Reset brings back; null: there is none.
        /// </summary>
        public virtual string DefaultCommand => null;

        /// <summary>
        /// The experiment's own commands of before (<see cref="DefaultCommand"/> as it was, made with the settings
        /// of now): a command kept that is one of them, but for its layout, was never the user's, and follows the
        /// settings again. None by default.
        /// </summary>
        public virtual IEnumerable<string> FormerDefaultCommands => Array.Empty<string>();

        /// <summary>Whether a command is the experiment's own, of now or of before (<see cref="FormerDefaultCommands"/>), but for its layout.</summary>
        public bool IsDefaultCommand(string written) => IsDefault(written, DefaultCommand, FormerDefaultCommands);

        /// <summary>Whether a command is <paramref name="defaultCommand"/> or one of <paramref name="former"/>, but for its layout.</summary>
        public static bool IsDefault(string written, string defaultCommand, IEnumerable<string> former)
        {
            if (written == null) return false;
            if (defaultCommand != null && CommandTemplate.SameWords(written, defaultCommand)) return true;
            if (former != null)
                foreach (string one in former)
                    if (!string.IsNullOrWhiteSpace(one) && CommandTemplate.SameWords(written, one)) return true;
            return false;
        }

        /// <summary>What the experiment says of the terminal its command needs (which programs it must find there); shown with the command.</summary>
        public virtual string CommandNote => null;

        /// <summary>The name the user's own command is kept under, in the scene and in a setup.</summary>
        public const string CommandField = nameof(command);

        [SerializeField, Tooltip("The reconstruction's command line as the user wrote it; empty: the experiment's own, which follows the display's settings.")]
        private string command = string.Empty;

        /// <summary>A variable of the user's own: written {Name} in the command, its value put in as written.</summary>
        [Serializable]
        public sealed class Variable
        {
            public string Name = string.Empty;
            public string Value = string.Empty;
        }

        /// <summary>The name the user's own variables are kept under, in the scene and in a setup.</summary>
        public const string VariablesField = nameof(variables);

        [SerializeField, Tooltip("Variables of the user's own, written {name} in the command: each value put in as written, the {names} in it filled in.")]
        private List<Variable> variables = new List<Variable>();

        /// <summary>The user's own variables as they are kept, their names not yet checked (<see cref="Variables"/> checks them).</summary>
        public IReadOnlyList<Variable> YourVariables => variables;

        /// <summary>The reconstruction's command line: the user's own, else the experiment's (<see cref="DefaultCommand"/>).</summary>
        public string Command => CommandIsDefault ? DefaultCommand ?? string.Empty : command;

        /// <summary>
        /// Whether the command is the experiment's own, which follows the display's settings, rather than one
        /// the user wrote. A command kept that is the experiment's but for its layout (spaces, lines) is the experiment's.
        /// </summary>
        public bool CommandIsDefault => string.IsNullOrWhiteSpace(command) || IsDefaultCommand(command);

        /// <summary>
        /// What is kept of a command the user wrote: nothing when it is the experiment's own as it stands, but
        /// for its layout (the command then follows the settings again), else the line as written.
        /// </summary>
        public string CommandKept(string written) =>
            string.IsNullOrWhiteSpace(written) || IsDefaultCommand(written) ? string.Empty : written;

        /// <summary>
        /// Forgets the command kept when it is the experiment's own but for its layout (one saved before the
        /// experiment laid it out anew, say): the command then follows the settings again.
        /// </summary>
        public void ForgetCommandIfDefault()
        {
            if (!string.IsNullOrEmpty(command) && CommandKept(command).Length == 0) command = string.Empty;
        }

        protected virtual void OnValidate()
        {
            ForgetCommandIfDefault();
            if (!isActiveAndEnabled) return;
            RootView.Physics.Verdict.Layout = Classifier; // its names as just edited
            RootView.Physics.Truth.Code = StatusCode;
            RootView.Physics.Kinematics.ClassesOf = ClassesOf;
#if UNITY_EDITOR
            // the window about the impact holds the collisions' hits as the layout names them: the clock held to it again,
            // at the editor's next update (not from within validation, which must not tell the layers)
            UnityEditor.EditorApplication.update -= ReframeOnce;
            UnityEditor.EditorApplication.update += ReframeOnce;
#endif
        }

#if UNITY_EDITOR
        private static void ReframeOnce()
        {
            UnityEditor.EditorApplication.update -= ReframeOnce;
            RootView.Physics.EventQueue.Reframe();
        }
#endif

        /// <summary>
        /// The variables of the command, in the order a table shows them: those the display works out — "input",
        /// the event file; "output", where the reconstruction is written (<paramref name="output"/>); "events", how
        /// many are read; "project", the project's folder; the files the experiment names one for
        /// (<see cref="EventInputAttribute.Placeholder"/>), and its own (<see cref="MoreVariables"/>) — then the
        /// experiment's settings (<see cref="EventSettingAttribute.Placeholder"/>), then the user's own, each with
        /// what is wrong with it. A file is given by its full path; a value that is not set is empty. Names, case aside.
        /// </summary>
        public List<CommandVariable> Variables(string output) => Variables(output, null, 0, out _, out _);

        // input and events: those of another file than EventFile (one event of the particle gun, written out), when given
        private List<CommandVariable> Variables(string output, string inputFile, int events, out Dictionary<string, string> values, out Dictionary<string, string> asWritten)
        {
            var all = new List<CommandVariable>
            {
                inputFile != null
                    ? CommandVariable.Computed("input", inputFile, "The file of events the reconstruction reads: its full path.")
                    : CommandVariable.Computed("input", ExperimentScene.Absolute(EventFile), "The event file the reconstruction reads, chosen in Files above: its full path."),
                CommandVariable.Computed("output", output, "Where the reconstruction is written, as a full path: Read result reads it."),
                events > 0
                    ? CommandVariable.Computed("events", events.ToString(CultureInfo.InvariantCulture), "How many events the file read holds.")
                    : CommandVariable.Computed("events", Events.ToString(CultureInfo.InvariantCulture), "How many events are read: Events To Read, on the scene's " + nameof(ExperimentScene) + "."),
                CommandVariable.Computed("project", Path.GetDirectoryName(Application.dataPath), "The project's folder, where the command runs."),
            };
            var settings = new List<CommandVariable>();
            List<InputFile> inputs = Inputs();
            for (Type type = GetType(); type != null && type != typeof(EventDisplay); type = type.BaseType)
                foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    var input = field.GetCustomAttribute<EventInputAttribute>();
                    if (input != null && !string.IsNullOrEmpty(input.Placeholder) && field.FieldType == typeof(string))
                        all.Add(CommandVariable.Computed(input.Placeholder, ExperimentScene.Absolute(field.GetValue(this) as string),
                            $"The {input.Label} file, chosen in Files above: its full path."));
                    var setting = field.GetCustomAttribute<EventSettingAttribute>();
                    if (setting == null || string.IsNullOrEmpty(setting.Placeholder)) continue;
                    var row = new CommandVariable
                    {
                        Name = setting.Placeholder,
                        Value = Said(field.GetValue(this)),
                        Kind = CommandVariableKind.Setting,
                        Label = setting.Label,
                        AsWritten = setting.AsWritten,
                        Field = field.Name,
                        From = (setting.Label + "\n" + field.GetCustomAttribute<TooltipAttribute>()?.tooltip).Trim(),
                    };
                    if (!string.IsNullOrEmpty(setting.UsedWith))
                        foreach (InputFile file in inputs)
                            if (file.Field.Name == setting.UsedWith)
                            {
                                row.Used = file.Set;
                                row.From += $" Used only with a {file.Is.Label} file.";
                            }
                    settings.Add(row);
                }
            foreach (CommandVariable more in MoreVariables(output))
            {
                more.Kind = CommandVariableKind.Computed;
                all.Add(more);
            }
            all.AddRange(settings);

            // the user's: a name that cannot be one is said on its row, and the variable is not used
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (CommandVariable one in all) taken.Add(one.Name);
            var ours = new HashSet<string>(taken, StringComparer.OrdinalIgnoreCase);
            foreach (Variable kept in variables)
            {
                string name = (kept?.Name ?? string.Empty).Trim();
                var row = new CommandVariable
                {
                    Name = name,
                    Value = kept?.Value ?? string.Empty,
                    Kind = CommandVariableKind.Yours,
                    AsWritten = true,
                    From = "Yours, kept with the setup: write it in the command as {" + (name.Length > 0 ? name : "name") + "}.",
                };
                row.Problem = name.Length == 0 ? "A variable needs a name."
                    : !CommandTemplate.IsName(name) ? $"\"{name}\" cannot be a name: letters, digits and _ only, not starting with a digit."
                    : ours.Contains(name) ? $"{{{name}}} is one of the command's own: choose another name."
                    : !taken.Add(name) ? $"Another variable above is named {{{name}}}: choose another name."
                    : null;
                row.Named = row.Problem == null;
                all.Add(row);
            }

            values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            asWritten = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (CommandVariable one in all)
                if (one.Named) (one.AsWritten ? asWritten : values)[one.Name] = one.Value;
            // a value written as shell text, filled in on its own: a name in it that is unknown, or leads back to it, is said on its row
            foreach (CommandVariable one in all)
                if (one.Named && one.AsWritten)
                    CommandTemplate.ExpandValue(one.Name, values, asWritten, out one.Problem);
            return all;
        }

        /// <summary>The values of the command's variables that are not the user's own (<see cref="Variables"/>), by name, case aside.</summary>
        public Dictionary<string, string> Placeholders(string output)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (CommandVariable one in Variables(output))
                if (one.Kind != CommandVariableKind.Yours) values[one.Name] = one.Value;
            return values;
        }

        // A setting's value as a command line writes it: numbers with a point, whatever the computer's language.
        private static string Said(object value)
        {
            switch (value)
            {
                case null: return string.Empty;
                case string text: return text.Trim();
                case bool yes: return yes ? "true" : "false";
                case double number: return number.ToString("R", CultureInfo.InvariantCulture);
                case float number: return number.ToString("R", CultureInfo.InvariantCulture);
                case IFormattable formattable: return formattable.ToString(null, CultureInfo.InvariantCulture);
                default: return value.ToString();
            }
        }

        /// <summary>
        /// The experiment's own variables, worked out beside the declared ones (a file made on the way, say),
        /// each with where its value comes from (<see cref="CommandVariable.Computed"/>).
        /// </summary>
        protected virtual IEnumerable<CommandVariable> MoreVariables(string output) => Array.Empty<CommandVariable>();

        /// <summary>
        /// The reconstruction of <see cref="EventFile"/> into <paramref name="output"/> as it would run: the
        /// command with its placeholders replaced, or the <see cref="EventDisplayCommand.Problem"/> that stops
        /// it. Null when the display has no command (<see cref="NoReconstruction"/> then says so).
        /// </summary>
        public virtual EventDisplayCommand Reconstruction(string output) => Reconstruction(output, null, 0);

        /// <summary>
        /// The same command on another file of events than <see cref="EventFile"/>: "{input}" is <paramref name="input"/>
        /// (a full path) and "{events}" <paramref name="events"/>, the rest as the display has it. One event of the
        /// particle gun, written out to be reconstructed, say.
        /// </summary>
        public EventDisplayCommand Reconstruction(string output, string input, int events)
        {
            string template = Command;
            if (string.IsNullOrWhiteSpace(template)) return null;
            int count = events > 0 ? events : Events;
            var made = new EventDisplayCommand
            {
                Template = template,
                Output = output,
                WorkingDirectory = Path.GetDirectoryName(Application.dataPath),
                Says = $"Reconstructing {count} event" + (count == 1 ? "" : "s") + $" of {Path.GetFileName(input ?? EventFile ?? string.Empty)}…",
            };
            Variables(output, input, events, out Dictionary<string, string> values, out Dictionary<string, string> asWritten);
            made.Line = CommandTemplate.Expand(template, values, asWritten, made.Filled, out made.Problem);
            return made;
        }

        /// <summary>
        /// The types of the experiment's own data model this display takes care of, each with the kind it is
        /// read as (the reader's kinds: "trackerHits", "clusters", … or "other" for one that is known and has
        /// nothing to draw). A type named here is no longer listed as unknown; what the user chose for it wins.
        /// </summary>
        public virtual IEnumerable<KeyValuePair<string, string>> Types => Array.Empty<KeyValuePair<string, string>>();

        /// <summary>
        /// Whether a collection of reconstructed hits holds the detector's own noise (electronics noise the
        /// experiment's reconstruction adds): such hits with nothing simulated about them are shown as noise,
        /// apart from what was wrongly reconstructed.
        /// </summary>
        public virtual bool HoldsNoise(string collection) => false;

        /// <summary>
        /// How the particles of the sources merged into one event are told apart, when the experiment's chain
        /// merges several (a collision and the background laid over it in a frame of time): the step of generator
        /// status from one source to the next. A particle of source k carries k times this plus the status its
        /// generator gave it, and is shown as background. 0: nothing is merged; every particle is the event's own.
        /// </summary>
        public virtual int SourceStatusStep => 0;

        /// <summary>
        /// Where the experiment's reconstruction writes what it made of an event: the class of physics it
        /// took it for, and which collision each hit belongs to (<see cref="RootView.Physics.VerdictLayout"/>).
        /// Null: it writes none, and nothing of the kind is read or shown.
        /// </summary>
        public virtual RootView.Physics.VerdictLayout Classifier => null;

        /// <summary>
        /// What the experiment writes into each particle's generator status beyond the generator's own code:
        /// the process it comes from, the collision of the frame, the band of background
        /// (<see cref="RootView.Physics.GeneratorStatusCode"/>). The ground truth of each event, shown beside what
        /// the reconstruction made of it. Null: the status is the generator's code alone (and the background, if
        /// any, is told apart by <see cref="SourceStatusStep"/>).
        /// </summary>
        public virtual RootView.Physics.GeneratorStatusCode StatusCode => null;

        /// <summary>
        /// The experiment's classes of physics a collision of these true kinematics can be (its Q², a charged
        /// or neutral current, a hadron come out whole: <see cref="RootView.Physics.Kinematics"/>), named beside
        /// the process when nothing else says it. None: the process is said alone.
        /// </summary>
        public virtual IReadOnlyList<string> ClassesOf(RootView.Physics.Kinematics kinematics) => null;

        protected virtual void OnEnable()
        {
            RootView.Physics.RecoQuality.NoiseIn = HoldsNoise;
            RootView.Physics.Verdict.Layout = Classifier;
            RootView.Physics.Truth.Code = StatusCode;
            RootView.Physics.Kinematics.ClassesOf = ClassesOf;
            // An event shown before the layout was set (one restored after a script reload, say) was held to the window
            // about its impact alone: held again to the window that holds its collisions' hits, about its candidate's impact.
            RootView.Physics.EventQueue.Reframe();
        }

        protected virtual void OnDisable()
        {
            if (RootView.Physics.RecoQuality.NoiseIn == (Func<string, bool>)HoldsNoise) RootView.Physics.RecoQuality.NoiseIn = null;
            if (RootView.Physics.Kinematics.ClassesOf == (Func<RootView.Physics.Kinematics, IReadOnlyList<string>>)ClassesOf) RootView.Physics.Kinematics.ClassesOf = null;
            RootView.Physics.Verdict.Layout = null;
            RootView.Physics.Truth.Code = null;
        }

        /// <summary>Why <see cref="Reconstruction"/> gives nothing, for the user.</summary>
        public virtual string NoReconstruction => "There is no command: write one to reconstruct. Read file reads the file as it is.";

        /// <summary>Where the reconstruction of <see cref="EventFile"/> is written: beside the project's data, under the file's name.</summary>
        public virtual string ReconstructionOutput
        {
            get
            {
                string name = Path.GetFileName(EventFile ?? string.Empty);
                foreach (string ending in new[] { ".edm4hep.root", ".root" })
                    if (name.EndsWith(ending, StringComparison.OrdinalIgnoreCase)) { name = name.Substring(0, name.Length - ending.Length); break; }
                if (name.Length == 0) name = "events";
                return ExperimentScene.Absolute(Path.Combine("var", "data", "reconstruction", name + ".reconstructed.root"));
            }
        }

        /// <summary>A file this display declares (<see cref="EventInputAttribute"/>): its field, what it is called, its path as set.</summary>
        public readonly struct InputFile
        {
            public readonly FieldInfo Field;
            public readonly EventInputAttribute Is;
            public readonly string Path;

            public InputFile(FieldInfo field, EventInputAttribute attribute, string path)
            {
                Field = field;
                Is = attribute;
                Path = path;
            }

            public bool Set => !string.IsNullOrEmpty(Path);
            public string Full => ExperimentScene.Absolute(Path);
            public bool There => Set && (Is.Extension == "/" ? Directory.Exists(Full) : File.Exists(Full));
        }

        /// <summary>The files this display declares, in the order of its fields.</summary>
        public List<InputFile> Inputs()
        {
            var found = new List<InputFile>();
            foreach (FieldInfo field in GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (field.FieldType != typeof(string)) continue;
                var attribute = field.GetCustomAttribute<EventInputAttribute>();
                if (attribute != null) found.Add(new InputFile(field, attribute, field.GetValue(this) as string));
            }
            return found;
        }

        /// <summary>What is still to be provided before anything can be shown, in a line; null when all is there.</summary>
        public virtual string Missing()
        {
            foreach (InputFile input in Inputs())
            {
                if (!input.Is.Required && !input.Set) continue;
                if (!input.Set) return $"{input.Is.Label}: to be chosen.";
                if (!input.There) return $"{input.Is.Label}: not on this computer ({input.Full}).";
            }
            return null;
        }

        private static EventDisplay lastFound;

        /// <summary>The event display of the active scene's experiment, or null.</summary>
        public static EventDisplay OfActiveScene()
        {
            ExperimentScene scene = ExperimentScene.OfActiveScene();
            if (scene == null) return lastFound = null;
            if (lastFound != null && lastFound.gameObject == scene.gameObject) return lastFound;
            return lastFound = scene.GetComponent<EventDisplay>();
        }
    }
}
