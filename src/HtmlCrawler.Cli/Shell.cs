using System;
using System.IO;
using HtmlCrawler.Core.Collections;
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
                    case "tree":
                        output.Write(HtmlWriter.Structure(RequireDocument().Root));
                        break;
                    case "save":
                        Require(args, 2, "SAVE <file.html>");
                        RequireDocument().Save(args[1]);
                        output.WriteLine("Saved to " + Path.GetFullPath(args[1]));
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
            catch (CommandException e)
            {
                output.WriteLine("Error: " + e.Message);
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

            document = HtmlDocument.Load(path);
            output.WriteLine("Loaded " + document.SourcePath);
        }

        private void Print(string path)
        {
            HtmlDocument doc = RequireDocument();
            MyList<XPathMatch> matches = XPathEngine.Select(doc.Root, path);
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
            output.WriteLine("  TREE                    show the tree model");
            output.WriteLine("  SAVE <file.html>        write the current document to a file");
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
