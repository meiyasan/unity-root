using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using RootView.Rendering;

namespace RootView.EditorTools
{
    /// <summary>
    /// A pipeline written as a bash script: the same steps, lines, variables and records as RootView's, to run anywhere the
    /// experiment's programs are found (inside its environment, on a cluster). It runs under macOS's bash 3.2 and later, and
    /// the records it leaves beside each step's log are read back by RootView.
    /// </summary>
    public static class PipelineScript
    {
        /// <summary>What a script's file name ends with: "pions-with-noise.pipeline.sh".</summary>
        public const string Ending = ".pipeline.sh";

        /// <summary>What the line of a script that says when it was written starts with: left out when scripts are compared (<see cref="Same"/>).</summary>
        public const string WrittenOn = "# Written by RootView on ";

        /// <summary>What a script is written with, beside the plan.</summary>
        public sealed class Options
        {
            /// <summary>What it is the pipeline of, for its header: "the setup \"pions with noise\"".</summary>
            public string Title;

            /// <summary>The project's folder from the script's own ("../../.."): the paths inside the project are written from it.</summary>
            public string ProjectFromScript;

            /// <summary>Run in, as RootView runs each step here: written in a comment, never run by the script.</summary>
            public string RunIn;

            /// <summary>Set up, as RootView runs it before each step here: the script's own set-up, to change for another computer.</summary>
            public string SetUp;

            /// <summary>When it is written, said in its header (the line left out when a script is compared with what would be written).</summary>
            public DateTime Written;

            /// <summary>The script's file name, as its usage says it (<see cref="FileName"/> of the setup); null: "pipeline.sh".</summary>
            public string File;
        }

        /// <summary>
        /// The script of a plan: its steps, their lines, the variables with their values as defaults, the records. Throws
        /// <see cref="InvalidOperationException"/> with what to do when a variable cannot be one of the script's
        /// (<see cref="Refused"/>), or a step's id cannot name a function of it.
        /// </summary>
        public static string Write(Pipeline plan, Options options)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            string refused = Refused(plan.Variables);
            if (refused != null) throw new InvalidOperationException(refused);
            foreach (PlannedStep step in plan.Steps)
                if (!CommandTemplate.IsName(step.Step.Id))
                    throw new InvalidOperationException($"The step \"{step.Step.Id}\" cannot be written into a script: a step's id is letters, digits and _.");
            return new Writer(plan, options ?? new Options()).Text();
        }

        /// <summary>
        /// A step's line as a function of the script, step_&lt;id&gt;: {x} as "${x}" (a quote it stands within closed and opened
        /// again), a shell text alone as "${x[@]}" (<see cref="Pipeline.InScript"/>). A step without a line, or whose line names
        /// a variable the table does not have, gets a function that says so and returns 64.
        /// </summary>
        public static string FunctionOf(PlannedStep step, IReadOnlyList<CommandVariable> variables)
        {
            if (step == null) throw new ArgumentNullException(nameof(step));
            var text = new StringBuilder();
            text.Append(FunctionName(step.Step.Id)).Append("() {\n");
            string line = (step.Line ?? string.Empty).Replace("\r\n", "\n").Trim();
            string unknown = line.Length > 0 ? Unknown(line, variables) : null;
            if (line.Length == 0)
            {
                string hint = OneLine(step.Step.LineHint).Trim();
                if (hint.Length > 0 && !hint.EndsWith(".", StringComparison.Ordinal)) hint += ".";
                string said = $"{step.Step.Title} has no line yet.{(hint.Length > 0 ? " " + hint : string.Empty)} Write its line in RootView, then write this script again.";
                text.Append("  echo ").Append(SingleQuoted(said)).Append(" >&2\n  return 64\n");
            }
            else if (unknown != null)
            {
                string said = $"{step.Step.Title}: {{{unknown}}} is not a variable of the script. Set its line right in RootView, then write this script again.";
                text.Append("  echo ").Append(SingleQuoted(said)).Append(" >&2\n  return 64\n");
            }
            else
            {
                string body = Indented(Pipeline.InScript(line, variables));
                text.Append(body).Append('\n');
                // a line that ends continued would take the closing brace in
                if (body.EndsWith("\\", StringComparison.Ordinal)) text.Append('\n');
            }
            return text.Append("}\n").ToString();
        }

        // Whether a step's function runs its line: it has one, and the table has every name it uses.
        private static bool Written(PlannedStep step, IReadOnlyList<CommandVariable> variables)
        {
            string line = (step.Line ?? string.Empty).Trim();
            return line.Length > 0 && Unknown(line, variables) == null;
        }

        /// <summary>Whether two scripts are the same but for the line that says when each was written (<see cref="WrittenOn"/>).</summary>
        public static bool Same(string script, string other)
        {
            if (script == null || other == null) return script == other;
            return string.Equals(WithoutDate(script), WithoutDate(other), StringComparison.Ordinal);
        }

        /// <summary>The file name of a setup's script, to type on a cluster: spaces and the like as hyphens ("pions with noise": "pions-with-noise.pipeline.sh").</summary>
        public static string FileName(string setup)
        {
            var name = new StringBuilder();
            foreach (char c in (setup ?? string.Empty).Trim())
            {
                if (char.IsLetterOrDigit(c) || c == '.' || c == '_' || c == '+' || c == '-') name.Append(c);
                else if (name.Length > 0 && name[name.Length - 1] != '-') name.Append('-');
            }
            string made = name.ToString().Trim('-', '.');
            return (made.Length > 0 ? made : "pipeline") + Ending;
        }

        // The names a variable of the script cannot take: the shell's own (bash's and POSIX's), which the script's variables
        // would change for every program it starts.
        private static readonly HashSet<string> ShellNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "PATH", "HOME", "IFS", "PWD", "OLDPWD", "SHELL", "SHELLOPTS", "BASHOPTS", "USER", "LOGNAME", "HOSTNAME", "HOSTTYPE", "OSTYPE",
            "MACHTYPE", "TERM", "LANG", "LANGUAGE", "TZ", "TMPDIR", "PS0", "PS1", "PS2", "PS3", "PS4", "UID", "EUID", "PPID", "GROUPS", "RANDOM",
            "SRANDOM", "SECONDS", "EPOCHSECONDS", "EPOCHREALTIME", "LINENO", "OPTIND", "OPTARG", "OPTERR", "REPLY", "BASH", "BASHPID", "BASH_ENV",
            "BASH_SOURCE", "BASH_LINENO", "BASH_REMATCH", "BASH_VERSION", "BASH_VERSINFO", "BASH_ARGV", "BASH_ARGV0", "BASH_ARGC", "BASH_COMMAND",
            "BASH_SUBSHELL", "BASH_ALIASES", "BASH_CMDS", "BASH_COMPAT", "BASH_EXECUTION_STRING", "BASH_XTRACEFD", "BASH_LOADABLES_PATH", "ENV",
            "CDPATH", "FUNCNAME", "PIPESTATUS", "SHLVL", "COLUMNS", "LINES", "MAIL", "MAILCHECK", "MAILPATH", "HISTFILE", "HISTSIZE",
            "HISTFILESIZE", "HISTCONTROL", "HISTIGNORE", "HISTTIMEFORMAT", "HISTCMD", "PROMPT_COMMAND", "PROMPT_DIRTRIM", "DIRSTACK", "FCEDIT",
            "FIGNORE", "GLOBIGNORE", "HOSTFILE", "IGNOREEOF", "INPUTRC", "POSIXLY_CORRECT", "TIMEFORMAT", "TMOUT", "COPROC", "MAPFILE",
            "COMP_WORDS", "COMP_CWORD", "COMP_LINE", "COMP_POINT", "COMPREPLY", "auto_resume", "histchars", "_",
            "LD_LIBRARY_PATH", "DYLD_LIBRARY_PATH", "PYTHONPATH",
        };

        // The script's own variables beside the table's, set from outside as the table's are: the run's name, where its files
        // go, where its records go.
        private static readonly string[] OwnNames = { "name", "folder", "records" };

        // What the script's own names start with: none of the table's may.
        private const string OwnPrefix = "rootview_";

        // What a shell text's text is kept under in the script: <name>_text, made into the array <name>.
        private const string TextEnding = Pipeline.TextEnding;

        /// <summary>
        /// Why a variable cannot be one of the script's: a name of the shell's own (PATH, HOME, IFS…), one the script keeps
        /// for itself (name, folder, records, rootview_…), or the text of a shell text of the table (&lt;name&gt;_text). Null:
        /// every variable can be.
        /// </summary>
        public static string Refused(IReadOnlyList<CommandVariable> variables)
        {
            if (variables == null) return null;
            var texts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (CommandVariable one in variables)
                if (one != null && one.Named && IsText(one)) texts.Add(one.Name + TextEnding);
            foreach (CommandVariable one in variables)
            {
                if (one == null || !one.Named || string.IsNullOrEmpty(one.Name)) continue;
                if (ShellNames.Contains(one.Name) || Array.IndexOf(OwnNames, one.Name) >= 0 ||
                    one.Name.StartsWith(OwnPrefix, StringComparison.OrdinalIgnoreCase) || texts.Contains(one.Name))
                    return $"{{{one.Name}}} cannot be a variable of the script: rename it.";
            }
            return null;
        }

        // ---- writing -----------------------------------------------------------------------------------

        // A script of a plan, written section by section.
        private sealed class Writer
        {
            // where the comments after the variables start, at most
            private const int CommentColumn = 66;

            private readonly Pipeline plan;
            private readonly Options options;
            private readonly StringBuilder text = new StringBuilder(16384);
            // the rows the script has, each name once, in the table's order
            private readonly List<CommandVariable> rows = new List<CommandVariable>();
            // the first step that writes each file: its own file, or one the user's command may write (Own false)
            private readonly Dictionary<string, (PlannedStep Step, string Ending, bool Own)> made =
                new Dictionary<string, (PlannedStep Step, string Ending, bool Own)>(StringComparer.OrdinalIgnoreCase);
            private readonly List<string> ids = new List<string>();

            internal Writer(Pipeline plan, Options options)
            {
                this.plan = plan;
                this.options = options;
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (CommandVariable one in plan.Variables)
                    if (one != null && one.Named && CommandTemplate.IsName(one.Name) && names.Add(one.Name)) rows.Add(one);
                foreach (PlannedStep step in plan.Steps)
                {
                    ids.Add(step.Step.Id);
                    foreach (KeyValuePair<string, string> written in step.Step.Writes)
                        if (!made.ContainsKey(written.Key) && Row(written.Key) != null) made[written.Key] = (step, written.Value ?? string.Empty, true);
                    foreach (KeyValuePair<string, string> written in step.MayWrite)
                        if (!made.ContainsKey(written.Key) && Row(written.Key) != null) made[written.Key] = (step, written.Value ?? string.Empty, false);
                }
            }

            internal string Text()
            {
                int helpEnd = Header();
                Put("set -eo pipefail");
                Variables();
                Steps();
                // read before the files are set: --only gives its step its own files, even a step that is off
                Options(helpEnd);
                Made();
                Texts();
                Data();
                Record();
                SetUp();
                Functions();
                Running();
                return text.ToString();
            }

            // ---- the header: usage, the steps, the records, Run in ----

            private int Header()
            {
                string file = options.File;
                file = string.IsNullOrWhiteSpace(file) ? "pipeline.sh" : CommandTemplate.Quote(file.Trim());
                DateTime written = options.Written == default(DateTime) ? DateTime.Now : options.Written;
                string title = string.IsNullOrWhiteSpace(options.Title) ? "A pipeline" : "The pipeline of " + OneLine(options.Title).Trim();
                Put("#!/usr/bin/env bash");
                Put($"# {title}, as RootView runs it{(ids.Count > 0 ? ": " + string.Join(", ", ids) : string.Empty)}.");
                Put(WrittenOn + written.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".");
                Put("# Run it where the experiment's programs are found: in its environment, on this computer or on a cluster.");
                Put("#");
                var usage = new List<(string Code, string Comment)> { ($"bash {file}", "the steps that are on, in order; stops at the first failure") };
                if (ids.Count > 0)
                {
                    usage.Add(($"bash {file} --from {ids[Math.Min(1, ids.Count - 1)]}", "that step and the ones after it that are on"));
                    usage.Add(($"bash {file} --only {ids[ids.Count - 1]}", "one step, on or off"));
                }
                usage.Add(($"bash {file} --list", "the steps and the variables, with their values"));
                if (ids.Count > 0) usage.Add(($"bash {file} --show {ids[0]}", "a step's line"));
                CommandVariable count = rows.Find(one => one.Type == VariableType.Count && !made.ContainsKey(one.Name) && !IsText(one));
                if (count != null) usage.Add(($"{count.Name}=100 bash {file}", "a variable set from outside, by its name"));
                CommandVariable shellText = rows.Find(IsText);
                if (shellText != null) usage.Add(($"{shellText.Name}{TextEnding}='-a 1 -b \"two words\"' bash {file}", "a shell text, by its name and _text: its words as written"));
                int width = 0;
                foreach ((string Code, string Comment) one in usage) width = Math.Max(width, one.Code.Length);
                foreach ((string Code, string Comment) one in usage) Put("#   " + one.Code.PadRight(width + 3) + one.Comment);
                Put("#");
                StepTable();
                Put("#");
                Put("# Each step runs in its records' folder, $records (or Library/RootView/Pipeline/$name in the project, when that folder is");
                Put("# inside Assets or Packages), so the files a program leaves where it runs stay with the step's records. Each step leaves");
                Put("# its log and its state there (<step>.log, <step>.state): copy that folder back with the files made, and RootView shows");
                Put("# each step's state, time and log from them.");
                string runIn = (options.RunIn ?? plan.RunIn ?? string.Empty).Replace("\r\n", "\n").Trim();
                if (runIn.Length > 0)
                {
                    Put("# In RootView each line runs through:");
                    foreach (string line in runIn.Split('\n')) Put("#   " + line.TrimEnd());
                }
                return Lines();
            }

            // The steps, a line each: id, program, what it reads and writes, when it is on.
            private void StepTable()
            {
                var table = new List<string[]> { new[] { "step", "program", "reads -> writes", "on" } };
                foreach (PlannedStep step in plan.Steps)
                {
                    var writes = new List<string>();
                    foreach (KeyValuePair<string, string> written in step.Step.Writes) writes.Add(written.Key);
                    foreach (KeyValuePair<string, string> written in step.MayWrite) writes.Add(written.Key);
                    string program = string.IsNullOrWhiteSpace(step.Line) ? "(no line yet)" : Pipeline.ProgramOf(step.Line) ?? step.Step.Program ?? string.Empty;
                    string files = (step.Step.Reads.Count > 0 ? string.Join(", ", step.Step.Reads) : "-") + " -> " + (writes.Count > 0 ? string.Join(", ", writes) : "-");
                    table.Add(new[] { step.Step.Id, program, files, OnSaid(step) });
                }
                var widths = new int[3];
                foreach (string[] row in table)
                    for (int i = 0; i < 3; i++) widths[i] = Math.Max(widths[i], row[i].Length);
                foreach (string[] row in table)
                    Put(("#   " + row[0].PadRight(widths[0] + 3) + row[1].PadRight(widths[1] + 3) + row[2].PadRight(widths[2] + 3) + row[3]).TrimEnd());
            }

            // When a step is on, said in the step table.
            private static string OnSaid(PlannedStep step)
            {
                string said;
                if (step.SwitchedOff) said = "switched off in RootView (--only runs it)";
                else if (string.IsNullOrWhiteSpace(step.Line)) said = "when its line is written";
                else if (step.Step.OnlyWith.Count > 0)
                {
                    var needed = new List<string>();
                    foreach (string one in step.Step.OnlyWith) needed.Add("{" + one + "}");
                    var gives = new List<string>();
                    foreach (KeyValuePair<string, string> one in step.Step.OffGives) gives.Add($"{one.Key} is {one.Value}");
                    said = "with " + string.Join(" and ", needed) + (gives.Count > 0 ? $" (off: {string.Join(", ", gives)})" : string.Empty);
                }
                else said = "always";
                if (step.Step.Place == StepPlace.Elsewhere)
                    said += $"; runs {(string.IsNullOrWhiteSpace(step.Step.Elsewhere) ? "elsewhere" : OneLine(step.Step.Elsewhere).Trim())}, not in RootView";
                return said;
            }

            // ---- the variables ----

            private void Variables()
            {
                Put();
                Put(Rule("the variables: each set from outside by its name, else as RootView has it"));
                var lines = new List<(string Code, string Comment)>();
                string fromScript = options.ProjectFromScript;
                string project;
                if (fromScript != null)
                    project = "\"$(cd \"$(dirname \"${BASH_SOURCE[0]}\")" + (fromScript.Trim().Length > 0 ? "/" + InDouble(fromScript.Trim().TrimEnd('/')) : string.Empty) + "\" && pwd)\"";
                else if (!string.IsNullOrEmpty(plan.Project)) project = DoubleQuoted(plan.Project);
                else project = "\"$(cd \"$(dirname \"${BASH_SOURCE[0]}\")\" && pwd)\"";
                lines.Add(("[ -n \"$project\" ] || project=" + project, fromScript != null ? "the project's folder, from the script's own place" : "the project's folder"));
                lines.Add(("[ -n \"$name\" ] || name=" + DoubleQuoted(plan.Name), "the run's name: the files made are named after it"));
                lines.Add(("[ -n \"$folder\" ] || folder=" + Literal(plan.Folder), "where the files made go"));
                lines.Add(("[ -n \"$records\" ] || records=\"$folder/$name.pipeline\"", "where each step keeps its log and its state"));
                foreach (CommandVariable row in rows)
                {
                    if (IsProject(row) || made.ContainsKey(row.Name)) continue;
                    if (IsText(row))
                        lines.Add(($"[ -n \"${{{row.Name}{TextEnding}+set}}\" ] || {row.Name}{TextEnding}={SingleQuoted(TextOf(row))}", Said(row)));
                    else
                        lines.Add(($"[ -n \"${{{row.Name}+set}}\" ] || {row.Name}={Literal(row.Value)}", Said(row)));
                }
                Aligned(lines);
                Put("# a path set from outside from the folder the script started in, made whole: each step runs in another folder");
                Put("rootview_whole() { case $1 in \"\"|/*) printf '%s' \"$1\";; *) printf '%s/%s' \"$PWD\" \"$1\";; esac; }");
                Put("project=$(rootview_whole \"$project\"); folder=$(rootview_whole \"$folder\"); records=$(rootview_whole \"$records\")");
                Put("# where each step runs: its records' folder, unless Unity would import what is left there");
                Put("case \"$records/\" in \"$project/Assets/\"*|\"$project/Packages/\"*) rootview_work=\"$project/Library/RootView/Pipeline/$name\";; *) rootview_work=$records;; esac");
            }

            // What a row's comment says: what it holds, and which steps use and make it.
            private string Said(CommandVariable row)
            {
                string label = OneLine(row.Label).Trim();
                string said = (label.Length > 0 ? label + ": " : string.Empty) + TypeSaid(row) + ".";
                string used = OneLine(plan.UsedSaid(row)).Trim();
                return used.Length > 0 ? said + " " + used : said + " No line uses it now.";
            }

            // ---- the steps: which are on ----

            private void Steps()
            {
                Put();
                Put(Rule("the steps: which are on"));
                Put($"rootview_steps=\"{string.Join(" ", ids)}\"");
                var off = new List<string>();
                foreach (PlannedStep step in plan.Steps)
                    if (step.SwitchedOff) off.Add(step.Step.Id);
                Aligned(new List<(string Code, string Comment)>
                {
                    ($"rootview_off=\"{string.Join(" ", off)}\"", "switched off in RootView: --only runs one all the same"),
                    ("rootview_set() { case $1 in *[![:space:]]*) return 0;; *) return 1;; esac; }", "a value set: more than spaces"),
                    ("rootview_above0() { awk -v x=\"$1\" 'BEGIN { exit !(x + 0 > 0) }'; }", "a number set: above 0"),
                });
                Put("rootview_on() {");
                Put("  case \" $rootview_off \" in *\" $1 \"*) return 1;; esac");
                Put("  case $1 in");
                foreach (PlannedStep step in plan.Steps)
                {
                    if (string.IsNullOrWhiteSpace(step.Line))
                    {
                        Put($"    {step.Step.Id}) false;;                                   # no line yet: --only {step.Step.Id} says so".TrimEnd());
                        continue;
                    }
                    if (step.Step.OnlyWith.Count == 0) continue;
                    var tests = new List<string>();
                    foreach (string needed in step.Step.OnlyWith) tests.Add(SetTest(needed));
                    Put($"    {step.Step.Id}) {string.Join(" && ", tests)};;");
                }
                Put("    *) true;;");
                Put("  esac");
                Put("}");
            }

            // Whether a variable a step needs is set, as RootView says it (Pipeline.IsSet).
            private string SetTest(string variable)
            {
                CommandVariable row = Row(variable);
                if (row == null) return "false";
                if (IsText(row)) return $"rootview_set \"${row.Name}{TextEnding}\"";
                if (row.Type == VariableType.Count || row.Type == VariableType.Number) return $"rootview_above0 \"${row.Name}\"";
                return $"rootview_set \"${row.Name}\"";
            }

            // ---- the options: read before the files are set ----

            // --from, --only, --show, --list, --help: read before the files are set, so that the step --only names writes its own
            // files where it would make them, even when it is off (never over the file it passes on, nor one chosen). --list
            // lists once they are set, as it says their values.
            private void Options(int helpEnd)
            {
                Put();
                Put(Rule("the options: read before the files are set, so that --only gives its step its own files"));
                Put("rootview_step() { case \" $rootview_steps \" in *\" $1 \"*) return 0;; esac; echo \"No step $1: the steps are $rootview_steps.\" >&2; return 1; }");
                Put("rootview_show() { sed -n \"/^step_$1() {\\$/,/^}\\$/p\" \"${BASH_SOURCE[0]}\"; }");
                Put("rootview_from=\"\"; rootview_only=\"\"; rootview_listing=\"\"");
                Put("while [ $# -gt 0 ]; do");
                Put("  case $1 in");
                Put("    --from|--only|--show)");
                Put("      if [ $# -lt 2 ]; then echo \"$1 needs a step: $rootview_steps.\" >&2; exit 2; fi");
                Put("      rootview_step \"$2\" || exit 2");
                Put("      case $1 in --from) rootview_from=$2;; --only) rootview_only=$2;; *) rootview_show \"$2\"; exit 0;; esac");
                Put("      shift 2;;");
                Put("    --list) rootview_listing=yes; shift;;");
                Put($"    -h|--help) sed -n '2,{helpEnd.ToString(CultureInfo.InvariantCulture)}p' \"${{BASH_SOURCE[0]}}\" | sed 's/^# \\{{0,1\\}}//'; exit 0;;");
                Put("    *) echo \"Unknown: $1 (--help says what this takes).\" >&2; exit 2;;");
                Put("  esac");
                Put("done");
            }

            // ---- the files made ----

            private void Made()
            {
                Put();
                Put(Rule("the files the steps make"));
                Put("# where their step writes them while it is on, or run by --only; else what it passes on, or as RootView has it.");
                Put("# A step that is off, run by --only, writes its own where it would make them, never over the file it passes on.");
                foreach (PlannedStep step in plan.Steps)
                    foreach (KeyValuePair<string, (PlannedStep Step, string Ending, bool Own)> file in made)
                    {
                        if (file.Value.Step != step) continue;
                        CommandVariable row = Row(file.Key);
                        string variable = row.Name;
                        string ending = file.Value.Ending;
                        string madePath = Path.Combine(plan.Folder, plan.Name + ending);
                        string madeForm = "\"$folder/$name" + InDouble(ending) + "\"";
                        string planned = plan.Value(variable);
                        // on: where it writes it (a file this run gives, or one chosen for a step elsewhere, as RootView has it)
                        string on = step.On && planned.Length > 0 && !SamePath(planned, madePath) ? Literal(planned) : madeForm;
                        if (!file.Value.Own)
                        {
                            Aligned(new List<(string Code, string Comment)> { ($"[ -n \"${variable}\" ] || {variable}={on}", Said(row)) });
                            continue;
                        }
                        // off: what it passes on, else the value declared, else where it would write it
                        string offValue;
                        if (step.Step.OffGives.TryGetValue(variable, out string source) && Row(source) is CommandVariable given && !IsText(given))
                            offValue = $"\"${given.Name}\"";
                        else
                        {
                            string declared = plan.Declared(variable);
                            offValue = declared.Length == 0 || SamePath(declared, madePath) ? madeForm : Literal(declared);
                        }
                        if (on != offValue)
                            Put($"if rootview_on {step.Step.Id} || [ \"$rootview_only\" = {step.Step.Id} ]; then [ -n \"${variable}\" ] || {variable}={on}; fi");
                        Aligned(new List<(string Code, string Comment)> { ($"[ -n \"${variable}\" ] || {variable}={offValue}", Said(row)) });
                    }
                var paths = new List<string>();
                foreach (CommandVariable row in rows)
                    if (!IsProject(row) && !IsText(row) && (row.Type == VariableType.File || row.Type == VariableType.Folder)) paths.Add(row.Name);
                if (paths.Count > 0)
                    Put($"for rootview_v in {string.Join(" ", paths)}; do printf -v \"$rootview_v\" '%s' \"$(rootview_whole \"${{!rootview_v}}\")\"; done  # files and folders made whole");
            }

            // ---- the shell texts made into words ----

            private void Texts()
            {
                var texts = TextsInOrder();
                if (texts.Count == 0)
                {
                    Put("rootview_texts() { :; }                                           # no shell text");
                    return;
                }
                Put("# the shell texts made into their words where each line runs, after Set up: as RootView's lines take them");
                Put("rootview_texts() {");
                foreach (CommandVariable row in texts)
                {
                    Put($"  eval \"{row.Name}=( ${row.Name}{TextEnding}");
                    Put(")\"");
                }
                Put("}");
            }

            // The shell texts, each after those it holds.
            private List<CommandVariable> TextsInOrder()
            {
                var order = new List<CommandVariable>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                void Visit(CommandVariable row)
                {
                    if (!seen.Add(row.Name)) return;
                    foreach (string name in CommandTemplate.Used(row.Value))
                        if (Row(name) is CommandVariable inner && IsText(inner)) Visit(inner);
                    order.Add(row);
                }
                foreach (CommandVariable row in rows)
                    if (IsText(row)) Visit(row);
                return order;
            }

            // ---- what each step reads, writes and needs; its line's fingerprint ----

            private void Data()
            {
                Put();
                Put(Rule("what each step reads (there before it runs), writes (anew) and needs set; its line's fingerprint"));
                var reads = new List<(string, string)>();
                var writes = new List<(string, string)>();
                var needs = new List<(string, string)>();
                var fingerprints = new List<(string, string)>();
                foreach (PlannedStep step in plan.Steps)
                {
                    reads.Add((step.Step.Id, string.Join(" ", Names(step.Reads.Keys))));
                    writes.Add((step.Step.Id, string.Join(" ", Names(step.Writes.Keys))));
                    var plain = new List<string>();
                    foreach (string name in step.Uses.Keys)
                        if (Row(name) is CommandVariable row && !IsText(row)) plain.Add(row.Name);
                    needs.Add((step.Step.Id, string.Join(" ", plain)));
                    fingerprints.Add((step.Step.Id, step.Fingerprint));
                }
                Put("# (another line makes what was made before out of date: RootView says so)");
                Put(CaseFunction("rootview_reads", reads));
                Put(CaseFunction("rootview_writes", writes));
                Put(CaseFunction("rootview_needs", needs));
                Put(CaseFunction("rootview_line_id", fingerprints));
            }

            // The rows' own names of variables (case as the table writes them).
            private List<string> Names(IEnumerable<string> variables)
            {
                var names = new List<string>();
                foreach (string one in variables)
                    if (Row(one) is CommandVariable row && !names.Contains(row.Name)) names.Add(row.Name);
                return names;
            }

            // A function that echoes, by step, a text: case $1 in a) echo …;; *) ;; esac.
            private static string CaseFunction(string name, List<(string Id, string Said)> said)
            {
                var text = new StringBuilder(name).Append("() { case $1 in");
                foreach ((string Id, string Said) one in said)
                    if (one.Said.Length > 0) text.Append(' ').Append(one.Id).Append(") echo ").Append(one.Said).Append(";;");
                return text.Append(" *) ;; esac; }").ToString();
            }

            // ---- the record of a step's run ----

            private void Record()
            {
                Put();
                Put("# A step's record, as RootView keeps it (key=value lines): its state, when it started (UTC), how long it took, its");
                Put("# exit code, this computer, its line's fingerprint, the files it read and wrote (from the project's folder when inside");
                Put("# it) and the other values its line used (a shell text as written). Arguments: state, seconds, exit code.");
                Put("rootview_record() {");
                Put("  printf 'step=%s\\nstate=%s\\nstarted=%s\\nseconds=%s\\nexit=%s\\nhost=%s\\nby=script\\nline=%s\\n' \\");
                Put("    \"$rootview_now\" \"$1\" \"$rootview_started\" \"$2\" \"$3\" \"$(hostname)\" \"$(rootview_line_id \"$rootview_now\")\"");
                Put("  case $rootview_now in");
                foreach (PlannedStep step in plan.Steps)
                {
                    var lines = new List<string>();
                    var files = new List<string>();
                    foreach (string one in Names(step.Reads.Keys)) if (!files.Contains(one)) files.Add(one);
                    foreach (string one in Names(step.Writes.Keys)) if (!files.Contains(one)) files.Add(one);
                    foreach (string one in files) lines.Add($"rootview_file {one} \"${one}\"");
                    foreach (string name in step.Uses.Keys)
                    {
                        if (!(Row(name) is CommandVariable row) || step.Reads.ContainsKey(name) || step.Writes.ContainsKey(name)) continue;
                        if (IsText(row)) lines.Add($"rootview_value {row.Name} \"${row.Name}{TextEnding}\"");
                        else if (row.Type == VariableType.File || row.Type == VariableType.Folder) lines.Add($"rootview_value {row.Name} \"$(rootview_kept \"${row.Name}\")\"");
                        else lines.Add($"rootview_value {row.Name} \"${row.Name}\"");
                    }
                    if (lines.Count == 0) continue;
                    Put($"    {step.Step.Id})");
                    foreach (string line in lines) Put("      " + line);
                    Put("      ;;");
                }
                Put("    *) ;;");
                Put("  esac");
                Put("}");
                Put("rootview_file() { if [ -n \"$2\" ]; then printf 'file.%s=%s\\n' \"$1\" \"$(rootview_line \"$(rootview_kept \"$2\")\")\"; fi; }");
                Put("rootview_value() { printf 'value.%s=%s\\n' \"$1\" \"$(rootview_line \"$2\")\"; }");
                Put("# a path as the records keep it: from the project's folder when inside it (the same on every computer)");
                Put("rootview_kept() { case $1 in \"$project\") printf '.';; \"$project\"/*) printf '%s' \"${1#\"$project\"/}\";; *) printf '%s' \"$1\";; esac; }");
                Put("rootview_line() { local rootview_text; rootview_text=${1//$'\\r\\n'/ }; rootview_text=${rootview_text//$'\\n'/ }; rootview_text=${rootview_text//$'\\r'/ }; printf '%s' \"$rootview_text\"; }");
            }

            // ---- Set up ----

            private void SetUp()
            {
                Put();
                string setUp = (options.SetUp ?? plan.SetUp ?? string.Empty).Replace("\r\n", "\n").Trim();
                if (setUp.Length == 0)
                {
                    Put("# Run before each step's line (Set up): nothing in RootView; what another computer needs goes here.");
                    Put("rootview_setup() {");
                    Put("  :");
                    Put("}");
                    return;
                }
                Put("# Run before each step's line, as RootView runs them here (Set up): change them for another computer.");
                Put("rootview_setup() {");
                Put(Indented(setUp));
                if (setUp.EndsWith("\\", StringComparison.Ordinal)) Put();
                Put("}");
            }

            // ---- the steps' lines ----

            private void Functions()
            {
                foreach (PlannedStep step in plan.Steps)
                {
                    Put();
                    string program = step.Step.Program != null ? $" ({step.Step.Program})" : string.Empty;
                    string does = OneLine(step.Step.Does).Trim();
                    Put($"# {step.Number}. {OneLine(step.Step.Title).Trim()}{program}{(does.Length > 0 ? ": " + does : ".")}");
                    if (step.Yours) Put("# Its line is the user's own.");
                    if (step.Step.Place == StepPlace.Elsewhere)
                        Put($"# It runs {(string.IsNullOrWhiteSpace(step.Step.Elsewhere) ? "elsewhere" : OneLine(step.Step.Elsewhere).Trim())}: RootView never runs it, this script does.");
                    text.Append(FunctionOf(step, plan.Variables));
                }
            }

            // ---- running ----

            private void Running()
            {
                Put();
                Put(Rule("running"));
                Put("# A step: what its line uses must be set and what it reads must be there; it runs in its working folder after Set up,");
                Put("# its output also in its log; what it writes must be written anew. Its record is kept beside its log, as RootView keeps it.");
                Put("rootview_run() {");
                Put("  local rootview_step=$1 rootview_v rootview_code");
                var unwritten = new List<string>();
                foreach (PlannedStep step in plan.Steps)
                    if (!Written(step, plan.Variables)) unwritten.Add(step.Step.Id);
                // a step without a line, or whose line names what the table does not have, only says so (64): nothing is checked or kept
                if (unwritten.Count > 0)
                    Put($"  case \"$rootview_step\" in {string.Join("|", unwritten)}) \"step_$rootview_step\"; return;; esac");
                Put("  for rootview_v in $(rootview_needs \"$rootview_step\"); do");
                Put("    if [ -z \"${!rootview_v}\" ]; then echo \"$rootview_step: {$rootview_v} has no value: set it ($rootview_v=...), --list shows the values.\" >&2; return 64; fi");
                Put("  done");
                Put("  for rootview_v in $(rootview_reads \"$rootview_step\"); do");
                Put("    if [ ! -e \"${!rootview_v}\" ]; then echo \"$rootview_step needs {$rootview_v}: $(rootview_kept \"${!rootview_v}\") is not there.\" >&2; return 66; fi");
                Put("  done");
                Put("  mkdir -p \"$records\" \"$rootview_work\" || return");
                Put("  for rootview_v in $(rootview_writes \"$rootview_step\"); do mkdir -p \"$(dirname \"${!rootview_v}\")\" || return; done");
                Put("  rootview_now=$rootview_step");
                Put("  rootview_start=$(date +%s)");
                Put("  rootview_started=$(date -u +%Y-%m-%dT%H:%M:%SZ)");
                Put("  rootview_keep running \"\" || return");
                Put("  ( set -e; rootview_setup; cd \"$rootview_work\"; rootview_texts; set +e +o pipefail; \"step_$rootview_step\" ) 2>&1 | tee \"$records/$rootview_step.log\"");
                Put("  rootview_code=${PIPESTATUS[0]}");
                Put("  if [ \"$rootview_code\" -eq 0 ]; then");
                Put("    # written anew: not older than the record kept as the step started (find sees parts of a second, test -ot whole ones)");
                Put("    for rootview_v in $(rootview_writes \"$rootview_step\"); do");
                Put("      if [ ! -f \"${!rootview_v}\" ] || [ ! -s \"${!rootview_v}\" ] || [ -n \"$(find \"$records/$rootview_step.state\" -newer \"${!rootview_v}\" 2>/dev/null)\" ]; then");
                Put("        echo \"$rootview_step ended well but did not write {$rootview_v}: $(rootview_kept \"${!rootview_v}\").\" >&2");
                Put("        rootview_code=65");
                Put("      fi");
                Put("    done");
                Put("  fi");
                Put("  if [ \"$rootview_code\" -eq 0 ]; then rootview_keep done 0; else rootview_keep failed \"$rootview_code\"; fi");
                Put("  rootview_now=\"\"");
                Put("  if [ \"$rootview_code\" -ne 0 ]; then echo \"Stopped at $rootview_step (exit $rootview_code): its log is $records/$rootview_step.log.\" >&2; fi");
                Put("  return \"$rootview_code\"");
                Put("}");
                Put();
                Put("# The record of the step running, written whole then moved over the last (as RootView writes it). Arguments: state, exit code.");
                Put("rootview_keep() {");
                Put("  local rootview_seconds=0");
                Put("  if [ \"$1\" != running ]; then rootview_seconds=$(( $(date +%s) - rootview_start )); fi");
                Put("  rootview_record \"$1\" \"$rootview_seconds\" \"$2\" > \"$records/$rootview_now.state.new\" &&");
                Put("    mv -f \"$records/$rootview_now.state.new\" \"$records/$rootview_now.state\"");
                Put("}");
                Put();
                Put("# Stopped (Ctrl-C, the cluster's scheduler): the step running is recorded as stopped.");
                Put("rootview_stopped() {");
                Put("  trap - INT TERM");
                Put("  if [ -n \"$rootview_now\" ]; then");
                Put("    rootview_keep stopped \"\" || true");
                Put("    echo \"Stopped at $rootview_now: its log is $records/$rootview_now.log.\" >&2");
                Put("  fi");
                Put("  exit \"$1\"");
                Put("}");
                Put("rootview_now=\"\"");
                Put("trap 'rootview_stopped 130' INT");
                Put("trap 'rootview_stopped 143' TERM");
                Put();
                Put("rootview_list() {");
                Put("  local rootview_s");
                Put("  for rootview_s in $rootview_steps; do");
                Put("    if rootview_on \"$rootview_s\"; then echo \"on   $rootview_s\"; else echo \"off  $rootview_s\"; fi");
                Put("  done");
                foreach (string name in new[] { "project", "name", "folder", "records" }) Put($"  echo \"{name}=${name}\"");
                foreach (CommandVariable row in rows)
                {
                    if (IsProject(row)) continue;
                    if (IsText(row)) Put($"  echo \"{row.Name}{TextEnding}=${row.Name}{TextEnding}\"");
                    else Put($"  echo \"{row.Name}=${row.Name}\"");
                }
                Put("}");
                Put("if [ -n \"$rootview_listing\" ]; then rootview_list; exit 0; fi");
                Put();
                Put("rootview_todo=\"\"");
                Put("if [ -n \"$rootview_only\" ]; then rootview_todo=\" $rootview_only\"");
                Put("else");
                Put("  rootview_going=\"\"");
                Put("  if [ -z \"$rootview_from\" ]; then rootview_going=yes; fi");
                Put("  for rootview_s in $rootview_steps; do");
                Put("    if [ \"$rootview_s\" = \"$rootview_from\" ]; then rootview_going=yes; fi");
                Put("    if [ -n \"$rootview_going\" ] && rootview_on \"$rootview_s\"; then rootview_todo=\"$rootview_todo $rootview_s\"; fi");
                Put("  done");
                Put("fi");
                Put("if [ -z \"$rootview_todo\" ]; then echo \"No step to run: --list says which are on.\" >&2; exit 0; fi");
                Put("# each step on its own, not within || (where bash would not stop Set up at its first failure)");
                Put("for rootview_s in $rootview_todo; do");
                Put("  set +e");
                Put("  rootview_run \"$rootview_s\"");
                Put("  rootview_code=$?");
                Put("  set -e");
                Put("  if [ \"$rootview_code\" -ne 0 ]; then exit \"$rootview_code\"; fi");
                Put("done");
                Put("echo \"Done:$rootview_todo.\"");
                Put("for rootview_s in $rootview_todo; do");
                Put("  for rootview_v in $(rootview_writes \"$rootview_s\"); do echo \"  $rootview_s wrote {$rootview_v}: $(rootview_kept \"${!rootview_v}\")\"; done");
                Put("done");
            }

            // ---- helpers ----

            private CommandVariable Row(string name)
            {
                if (string.IsNullOrEmpty(name)) return null;
                foreach (CommandVariable one in rows)
                    if (string.Equals(one.Name, name, StringComparison.OrdinalIgnoreCase)) return one;
                return null;
            }

            private static bool IsProject(CommandVariable row) => string.Equals(row.Name, "project", StringComparison.OrdinalIgnoreCase);

            // A shell text's text as the script keeps it: its {names} as the script's variables, on one line.
            private string TextOf(CommandVariable row) => OneLine(Pipeline.InScript(row.Value ?? string.Empty, plan.Variables));

            // A value within double quotes: from $project when inside the project's folder.
            private string Literal(string value)
            {
                value = value ?? string.Empty;
                string project = (plan.Project ?? string.Empty).Replace('\\', '/').TrimEnd('/');
                string path = value.Replace('\\', '/');
                if (project.Length > 0 && string.Equals(path.TrimEnd('/'), project, StringComparison.Ordinal)) return "\"$project\"";
                if (project.Length > 0 && path.StartsWith(project + "/", StringComparison.Ordinal)) return "\"$project" + InDouble(path.Substring(project.Length)) + "\"";
                return DoubleQuoted(value);
            }

            private void Aligned(List<(string Code, string Comment)> lines)
            {
                int width = 0;
                foreach ((string Code, string Comment) one in lines)
                    if (one.Code.Length + 2 <= CommentColumn) width = Math.Max(width, one.Code.Length);
                foreach ((string Code, string Comment) one in lines)
                    Put(string.IsNullOrEmpty(one.Comment) ? one.Code : one.Code.PadRight(width) + "  # " + one.Comment);
            }

            private void Put(string line = "") => text.Append(line).Append('\n');

            private int Lines()
            {
                int count = 0;
                for (int i = 0; i < text.Length; i++)
                    if (text[i] == '\n') count++;
                return count;
            }

            private static string Rule(string said)
            {
                string start = "# ---- " + said + " ";
                return start.Length >= 120 ? start.TrimEnd() : start + new string('-', 120 - start.Length);
            }
        }

        // ---- texts -------------------------------------------------------------------------------------

        // The name of a step's function in the script.
        private static string FunctionName(string id) => "step_" + id;

        private static bool IsText(CommandVariable row) => row.AsWritten || row.Type == VariableType.ShellText;

        private static string TypeSaid(CommandVariable row)
        {
            if (IsText(row)) return "shell text";
            switch (row.Type)
            {
                case VariableType.Folder: return "folder";
                case VariableType.Count: return "count";
                case VariableType.Number: return "number";
                case VariableType.Word: return "word";
                default: return "file";
            }
        }

        // The first name a line uses, or a shell text it uses holds, that the table does not have; null: none.
        private static string Unknown(string line, IReadOnlyList<CommandVariable> variables)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string Walk(string text)
            {
                foreach (string name in CommandTemplate.Used(text))
                {
                    if (!seen.Add(name)) continue;
                    CommandVariable row = null;
                    if (variables != null)
                        foreach (CommandVariable one in variables)
                            if (one != null && one.Named && string.Equals(one.Name, name, StringComparison.OrdinalIgnoreCase))
                            {
                                row = one;
                                break;
                            }
                    if (row == null) return name;
                    if (IsText(row) && Walk(row.Value) is string inner) return inner;
                }
                return null;
            }
            return Walk(line);
        }

        // A text laid out within a function: each line two spaces in, but for one that starts within quotes (a quoted text
        // over several lines keeps its own lines), and none when the text holds a here-document.
        private static string Indented(string body)
        {
            string[] lines = body.Split('\n');
            bool heredoc = body.Contains("<<");
            var text = new StringBuilder(body.Length + lines.Length * 2);
            char quote = '\0';
            for (int l = 0; l < lines.Length; l++)
            {
                string line = lines[l];
                if (l > 0) text.Append('\n');
                if (quote == '\0' && !heredoc && line.Length > 0) text.Append("  ");
                text.Append(line);
                quote = QuoteAtEnd(line, quote);
            }
            return text.ToString();
        }

        // The quote a line ends within ('"', '\'' or '\0'), from the one it starts within; a comment ends the line's words.
        private static char QuoteAtEnd(string line, char quote)
        {
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (quote == '\'')
                {
                    if (c == '\'') quote = '\0';
                }
                else if (c == '\\') i++;
                else if (quote == '"')
                {
                    if (c == '"') quote = '\0';
                }
                else if (c == '"' || c == '\'') quote = c;
                else if (c == '#' && (i == 0 || line[i - 1] == ' ' || line[i - 1] == '\t')) break;
            }
            return quote;
        }

        private static string WithoutDate(string script)
        {
            var kept = new StringBuilder(script.Length);
            foreach (string line in script.Replace("\r\n", "\n").Split('\n'))
                if (!line.StartsWith(WrittenOn, StringComparison.Ordinal)) kept.Append(line).Append('\n');
            return kept.ToString();
        }

        private static bool SamePath(string a, string b) =>
            string.Equals((a ?? string.Empty).Replace('\\', '/'), (b ?? string.Empty).Replace('\\', '/'), StringComparison.Ordinal);

        private static string OneLine(string value) =>
            (value ?? string.Empty).Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');

        // A value within "…": what the shell reads there (\ " $ `) escaped.
        private static string InDouble(string value)
        {
            var text = new StringBuilder(value.Length + 8);
            foreach (char c in value)
            {
                if (c == '\\' || c == '"' || c == '$' || c == '`') text.Append('\\');
                text.Append(c);
            }
            return text.ToString();
        }

        private static string DoubleQuoted(string value) => "\"" + InDouble(value ?? string.Empty) + "\"";

        private static string SingleQuoted(string value) => "'" + (value ?? string.Empty).Replace("'", "'\\''") + "'";
    }
}
