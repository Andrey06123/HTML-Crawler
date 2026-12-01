# HTML Crawler

A console program (C#, .NET 9) that loads an HTML file into a tree model and lets you
search and modify parts of the document with XPath-like paths.

All text processing and all helper data structures (list, stack, queue, hash table, heap,
tree) are written by hand. The project does not use `string.Split`, `string.IndexOf`, `Regex`, LINQ,
`System.Collections.Generic` collections, or ready-made compression libraries.

## Project layout

| Path | Contents |
| --- | --- |
| `src/HtmlCrawler.Core/Collections` | `MyList`, `MyStack`, `MyQueue`, `StringMap` (hash table) |
| `src/HtmlCrawler.Core/Text` | `Txt` string helpers, `TextBuilder` |
| `src/HtmlCrawler.Cli` | Console front end (`HtmlCrawler.exe`) |
| `tests/HtmlCrawler.Tests` | xUnit tests |

## Build

```
dotnet build
dotnet test
```
