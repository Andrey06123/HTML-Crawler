using System;
using System.IO;
using HtmlCrawler.Core.Archive;
using HtmlCrawler.Core.Collections;
using HtmlCrawler.Core.Compression;
using HtmlCrawler.Core.Dom;
using HtmlCrawler.Core.Parsing;
using HtmlCrawler.Core.Query;
using HtmlCrawler.Core.Text;

namespace HtmlCrawler.Cli
{
    /// <summary>Executes console commands against the loaded document.</summary>
    public sealed class Shell
    {
        private readonly TextWriter output;
        private HtmlDocument document;
        private readonly SearchOptions searchOptions = new SearchOptions();

        public Shell(TextWriter output)
        {
            this.output = output;
        }

        public HtmlDocument Document => document;

        /// <summary>Runs one command. Returns false when the shell should exit.</summary>
        public bool Execute(MyList<string> args)
        {
            if (args.Count == 0)
            {
                return true;
            }

            string command = Txt.ToLower(args[0]);
            try
            {
                switch (command)
                {
                    case "exit":
                    case "quit":
                        return false;
                    case "help":
                        PrintHelp();
                        break;
                    case "load":
                        Require(args, 2, "LOAD <file.html>");
                        Load(args[1]);
                        break;
                    case "print":
                        Require(args, 2, "PRINT \"<path>\"");
                        Print(args[1]);
                        break;
                    case "set":
                        Require(args, 3, "SET \"<path>\" \"<text or html>\"");
                        int changed = TreeEditor.Set(RequireDocument(), args[1], args[2], searchOptions);
                        output.WriteLine(changed == 0 ? "(no matches)" : "Updated " + Txt.FromInt(changed) + " node(s).");
                        break;
                    case "copy":
                        Require(args, 3, "COPY \"<source path>\" \"<target path>\"");
                        int copied = TreeEditor.Copy(RequireDocument(), args[1], args[2], searchOptions);
                        output.WriteLine(copied == 0 ? "(target path matches nothing)" : "Copied into " + Txt.FromInt(copied) + " node(s).");
                        break;
                    case "stats":
                        TreeStats stats = TreeStats.Compute(RequireDocument().Root);
                        output.WriteLine("Nodes in the document: " + Txt.FromInt(stats.LogicalNodes));
                        output.WriteLine("Node objects in memory: " + Txt.FromInt(stats.PhysicalNodes));
                        output.WriteLine("Shared node objects: " + Txt.FromInt(stats.SharedNodes));
                        break;
                    case "tree":
                        output.Write(HtmlWriter.Structure(RequireDocument().Root));
                        break;
                    case "save":
                        Require(args, 2, "SAVE <file.html>");
                        RequireDocument().Save(args[1]);
                        output.WriteLine("Saved to " + Path.GetFullPath(args[1]));
                        break;
                    case "archive":
                        Require(args, 2, "ARCHIVE <file.hca>");
                        Archive(args[1]);
                        break;
                    case "unarchive":
                        Require(args, 2, "UNARCHIVE <file.hca> [extract directory]");
                        Unarchive(args[1], args.Count > 2 ? args[2] : null);
                        break;
                    case "parallel":
                        SetParallel(args);
                        break;
                    case "bench":
                        Require(args, 2, "BENCH \"<path>\" [repetitions]");
                        Bench(args);
                        break;
                    case "generate":
                        Require(args, 3, "GENERATE <file.html> <sections>");
                        Generate(args[1], args[2]);
                        break;
                    case "view":
                        View();
                        break;
                    default:
                        output.WriteLine("Unknown command '" + args[0] + "'. Type HELP for the list of commands.");
                        break;
                }
            }
            catch (HtmlParseException e)
            {
                output.WriteLine("HTML error: " + e.Message);
            }
            catch (XPathException e)
            {
                output.WriteLine("Path error: " + e.Message);
            }
            catch (InvalidOperationException e)
            {
                output.WriteLine("Error: " + e.Message);
            }
            catch (CommandException e)
            {
                output.WriteLine("Error: " + e.Message);
            }
            catch (CorruptDataException e)
            {
                output.WriteLine("Archive error: " + e.Message);
            }
            catch (IOException e)
            {
                output.WriteLine("I/O error: " + e.Message);
            }
            catch (UnauthorizedAccessException e)
            {
                output.WriteLine("I/O error: " + e.Message);
            }

            return true;
        }

        public void Load(string path)
        {
            if (!File.Exists(path))
            {
                throw new CommandException("File not found: " + path);
            }

            if (HtmlArchive.IsArchive(path))
            {
                Unarchive(path, null);
                return;
            }

            document = HtmlDocument.Load(path);
            output.WriteLine("Loaded " + document.SourcePath);
        }

        private void Archive(string path)
        {
            HtmlArchive.Report report = HtmlArchive.Save(RequireDocument(), path);
            output.WriteLine("Archived to " + Path.GetFullPath(path));
            output.WriteLine("  resources: " + (report.Resources.Count == 0 ? "(none)" : Txt.Join(report.Resources, ", ")));
            if (report.Missing.Count > 0)
            {
                output.WriteLine("  WARNING, files not found (not archived): " + Txt.Join(report.Missing, ", "));
            }

            PrintRatio(report);
        }

        private void Unarchive(string path, string directory)
        {
            if (!File.Exists(path))
            {
                throw new CommandException("File not found: " + path);
            }

            document = HtmlArchive.Load(path, out HtmlArchive.Report report, directory);
            output.WriteLine("Loaded archive " + Path.GetFullPath(path));
            output.WriteLine("  document: " + document.SourcePath);
            output.WriteLine("  resources extracted to " + report.ExtractedTo + ": " +
                (report.Resources.Count == 0 ? "(none)" : Txt.Join(report.Resources, ", ")));
            PrintRatio(report);
        }

        private void PrintRatio(HtmlArchive.Report report)
        {
            double percent = report.OriginalBytes == 0 ? 100 : 100.0 * report.ArchiveBytes / report.OriginalBytes;
            output.WriteLine("  size: " + Txt.FromInt(report.OriginalBytes) + " bytes -> " + Txt.FromInt(report.ArchiveBytes) +
                " bytes (" + Numbers.Format(Math.Round(percent, 1)) + "%)");
        }

        private void Print(string path)
        {
            HtmlDocument doc = RequireDocument();
            MyList<XPathMatch> matches = XPathEngine.Select(doc.Root, path, searchOptions);
            if (matches.Count == 0)
            {
                output.WriteLine("(no matches)");
                return;
            }

            for (int i = 0; i < matches.Count; i++)
            {
                string value = matches[i].Value;
                if (Txt.EndsWith(value, "\n"))
                {
                    output.Write(value);
                }
                else
                {
                    output.WriteLine(value);
                }
            }
        }

        private void SetParallel(MyList<string> args)
        {
            if (args.Count >= 2)
            {
                string mode = Txt.ToLower(args[1]);
                if (Txt.AreEqual(mode, "on"))
                {
                    searchOptions.Parallel = true;
                }
                else if (Txt.AreEqual(mode, "off"))
                {
                    searchOptions.Parallel = false;
                }
                else
                {
                    throw new CommandException("Usage: PARALLEL ON|OFF [threads]");
                }
            }

            if (args.Count >= 3)
            {
                if (!Txt.TryParseInt(args[2], out int threads) || threads < 1)
                {
                    throw new CommandException("The number of threads must be a positive integer.");
                }

                searchOptions.MaxThreads = threads;
            }

            output.WriteLine("Parallel search: " + (searchOptions.Parallel ? "ON" : "OFF") + ", threads: " + Txt.FromInt(searchOptions.MaxThreads));
        }

        private void Bench(MyList<string> args)
        {
            HtmlDocument doc = RequireDocument();
            int repetitions = 5;
            if (args.Count >= 3 && (!Txt.TryParseInt(args[2], out repetitions) || repetitions < 1))
            {
                throw new CommandException("The number of repetitions must be a positive integer.");
            }

            XPathQuery query = XPathParser.Parse(args[1]);
            var parallel = new SearchOptions { Parallel = true, MaxThreads = searchOptions.MaxThreads };

            // Warm-up (JIT) and correctness check.
            MyList<XPathMatch> a = XPathEngine.Select(doc.Root, query, SearchOptions.Sequential);
            MyList<XPathMatch> b = XPathEngine.Select(doc.Root, query, parallel);
            bool same = a.Count == b.Count;
            for (int i = 0; same && i < a.Count; i++)
            {
                same = ReferenceEquals(a[i].Node, b[i].Node);
            }

            double sequentialMs = Measure(doc, query, SearchOptions.Sequential, repetitions);
            double parallelMs = Measure(doc, query, parallel, repetitions);
            output.WriteLine("Matches: " + Txt.FromInt(a.Count) + (same ? " (identical results)" : " (RESULTS DIFFER!)"));
            output.WriteLine("Sequential: " + Numbers.Format(Round(sequentialMs)) + " ms");
            output.WriteLine("Parallel (" + Txt.FromInt(parallel.MaxThreads) + " threads): " + Numbers.Format(Round(parallelMs)) + " ms");
            output.WriteLine("Speed-up: x" + Numbers.Format(Round(sequentialMs / parallelMs)));
        }

        private static double Measure(HtmlDocument doc, XPathQuery query, SearchOptions options, int repetitions)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < repetitions; i++)
            {
                XPathEngine.Select(doc.Root, query, options);
            }

            return watch.Elapsed.TotalMilliseconds / repetitions;
        }

        private static double Round(double value) => Math.Round(value, 2);

        private void Generate(string path, string sectionsText)
        {
            if (!Txt.TryParseInt(sectionsText, out int sections) || sections < 1)
            {
                throw new CommandException("The number of sections must be a positive integer.");
            }

            File.WriteAllText(path, DocumentGenerator.Generate(sections));
            output.WriteLine("Generated " + Path.GetFullPath(path) + " with " + Txt.FromInt(sections) + " sections. Use LOAD to open it.");
        }

        /// <summary>
        /// Opens the current (possibly modified) document in the GDI viewer: the document and its images
        /// are passed as a temporary archive, so unsaved SET/COPY changes are shown too.
        /// </summary>
        private void View()
        {
            HtmlDocument doc = RequireDocument();
            string viewer = FindViewer();
            if (viewer == null)
            {
                throw new CommandException("HtmlCrawler.Viewer.exe was not found. Build it with: dotnet build src/HtmlCrawler.Viewer");
            }

            string temp = Path.Combine(Path.GetTempPath(), "HtmlCrawlerViewer");
            Directory.CreateDirectory(temp);
            string name = doc.SourcePath == null ? "document" : Path.GetFileNameWithoutExtension(doc.SourcePath);
            string archive = Path.Combine(temp, name + HtmlArchive.Extension);
            HtmlArchive.Save(doc, archive);

            var start = new System.Diagnostics.ProcessStartInfo(viewer) { UseShellExecute = false };
            start.ArgumentList.Add(archive);
            System.Diagnostics.Process.Start(start);
            output.WriteLine("Opened the viewer.");
        }

        /// <summary>Looks for the viewer next to this program, then in the build output of the source tree.</summary>
        private static string FindViewer()
        {
            const string exe = "HtmlCrawler.Viewer.exe";
            string here = AppContext.BaseDirectory;
            if (File.Exists(Path.Combine(here, exe)))
            {
                return Path.Combine(here, exe);
            }

            string[] configurations = { "Release", "Debug" };
            DirectoryInfo dir = new DirectoryInfo(here);
            for (int up = 0; up < 8 && dir != null; up++, dir = dir.Parent)
            {
                for (int c = 0; c < configurations.Length; c++)
                {
                    string[] candidates =
                    {
                        Path.Combine(dir.FullName, "HtmlCrawler.Viewer", "bin", configurations[c], "net9.0-windows", exe),
                        Path.Combine(dir.FullName, "src", "HtmlCrawler.Viewer", "bin", configurations[c], "net9.0-windows", exe),
                    };
                    for (int i = 0; i < candidates.Length; i++)
                    {
                        if (File.Exists(candidates[i]))
                        {
                            return candidates[i];
                        }
                    }
                }
            }

            return null;
        }

        private HtmlDocument RequireDocument()
        {
            if (document == null)
            {
                throw new CommandException("No document is loaded. Use LOAD <file.html>.");
            }

            return document;
        }

        private static void Require(MyList<string> args, int count, string usage)
        {
            if (args.Count < count)
            {
                throw new CommandException("Usage: " + usage);
            }
        }

        private void PrintHelp()
        {
            output.WriteLine("Commands:");
            output.WriteLine("  LOAD <file.html>        load and parse an HTML file");
            output.WriteLine("  PRINT \"<path>\"          print the matching parts (\"//\" = whole document)");
            output.WriteLine("  SET \"<path>\" \"<value>\"  replace the content of the matching nodes with text/HTML");
            output.WriteLine("                          (attributes: SET \"//a/@href\" \"x.html\")");
            output.WriteLine("  COPY \"<src>\" \"<dst>\"    the content of <src> becomes the content of <dst>");
            output.WriteLine("                          (shallow copy, shared until one side is modified)");
            output.WriteLine("  TREE                    show the tree model (shared nodes are marked)");
            output.WriteLine("  STATS                   document nodes vs. node objects in memory");
            output.WriteLine("  SAVE <file.html>        write the current document to a file");
            output.WriteLine("  ARCHIVE <file.hca>      save document + images in one compressed file");
            output.WriteLine("  UNARCHIVE <file.hca> [dir]  load an archive (resources extracted to dir)");
            output.WriteLine("                          LOAD also recognizes archives");
            output.WriteLine("  PARALLEL ON|OFF [n]     parallel search on/off, n = number of threads");
            output.WriteLine("  BENCH \"<path>\" [reps]   compare sequential and parallel search time");
            output.WriteLine("  GENERATE <file> <n>     create a large test document with n sections");
            output.WriteLine("  VIEW                    show the current document in the GDI viewer (Windows)");
            output.WriteLine("  HELP                    this help");
            output.WriteLine("  EXIT                    quit");
        }
    }

    public sealed class CommandException : Exception
    {
        public CommandException(string message)
            : base(message)
        {
        }
    }
}
