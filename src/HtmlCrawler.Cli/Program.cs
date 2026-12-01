using System;
using HtmlCrawler.Core.Collections;
using HtmlCrawler.Core.Text;

namespace HtmlCrawler.Cli
{
    /// <summary>
    /// Usage:
    /// <code>
    /// HtmlCrawler &lt;file&gt;                       load the file and start the interactive console
    /// HtmlCrawler &lt;file&gt; &lt;COMMAND&gt; [args...]    load the file, run one command and exit
    /// HtmlCrawler                              start the interactive console (use LOAD)
    /// </code>
    /// </summary>
    public static class Program
    {
        public static int Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            var shell = new Shell(Console.Out);

            if (args.Length > 0)
            {
                var load = new MyList<string>();
                load.Add("load");
                load.Add(args[0]);
                shell.Execute(load);
                if (shell.Document == null)
                {
                    return 1;
                }
            }

            if (args.Length > 1)
            {
                var command = new MyList<string>(args.Length - 1);
                for (int i = 1; i < args.Length; i++)
                {
                    command.Add(args[i]);
                }

                shell.Execute(command);
                return 0;
            }

            Console.WriteLine("HTML Crawler. Type HELP for the list of commands.");
            while (true)
            {
                Console.Write("> ");
                string line = Console.ReadLine();
                if (line == null)
                {
                    return 0;
                }

                if (line.Length > 0 && line[0] == '﻿')
                {
                    line = Txt.Sub(line, 1); // byte-order mark from piped input
                }

                MyList<string> parts;
                try
                {
                    parts = Txt.SplitCommandLine(line);
                }
                catch (FormatException e)
                {
                    Console.WriteLine("Error: " + e.Message);
                    continue;
                }

                if (!shell.Execute(parts))
                {
                    return 0;
                }
            }
        }
    }
}
