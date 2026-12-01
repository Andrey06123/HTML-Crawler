# HTML Crawler

A console program (C#, .NET 9) that loads an HTML file into a tree model and lets you search, modify,
copy and archive parts of the document with XPath-like paths. An optional Windows viewer draws the
document with GDI.

All text processing and all helper data structures are written by hand:
- no `string.Split`, `IndexOf`, `Substring`, `Regex`, LINQ or `StringBuilder`;
- no `System.Collections.Generic` collections;
- no compression libraries.

## Build and run

```
dotnet build
dotnet test

cd samples
dotnet run --project ../src/HtmlCrawler.Cli -- sample.html                       # interactive console
dotnet run --project ../src/HtmlCrawler.Cli -- sample.html PRINT "//html/body/p"  # one command, then exit
```

The program takes its parameters from the command line:

```
HtmlCrawler <file.html | file.hca>                    load, then read commands from the console
HtmlCrawler <file.html | file.hca> <COMMAND> [args]   load, run one command, exit
HtmlCrawler                                           start empty (use LOAD)
```

Arguments that contain spaces or special characters go in double quotes. Single quotes inside them
are kept, for example `PRINT "//html/body/p[@id='p3']"`.

## Commands

| Command | Description |
| --- | --- |
| `LOAD <file>` | Parse an HTML file, or open a `.hca` archive. Errors are reported with line and column. |
| `PRINT "<path>"` | Print every match: the inner HTML of elements, the value of attributes, the whole document for `//`. |
| `SET "<path>" "<value>"` | Replace the content of every match with text or an HTML fragment. On `…/@attr` it sets the value. |
| `COPY "<src>" "<dst>"` | Make the content of `<src>` the content of `<dst>`: a shallow copy with copy-on-write. |
| `TREE` | Show the tree model. Nodes shared after COPY are marked `[shared xN]`. |
| `STATS` | Number of nodes in the document vs. node objects in memory. |
| `SAVE <file.html>` | Write the current document as HTML. |
| `ARCHIVE <file.hca>` | Save the document and its images in one compressed file. |
| `UNARCHIVE <file.hca> [dir]` | Load an archive. Resources are extracted to `dir` (default `<name>_files`). |
| `PARALLEL ON\|OFF [threads]` | Switch parallel search on or off (default on, one thread per CPU core). |
| `BENCH "<path>" [reps]` | Compare sequential and parallel search time, and check that both give the same results. |
| `GENERATE <file> <n>` | Create a large test document with `n` sections. |
| `VIEW` | Show the current document, including unsaved changes, in the GDI viewer. |
| `HELP`, `EXIT` | |

## The assignment's examples

```
PRINT "//"                                        -> the whole document
PRINT "//html/body/p"                             -> Text1  Text2  Text3
PRINT "//html/body/table/tr/td"                   -> 11  22  33  44
PRINT "//html/body/p[2]"                          -> Text2
PRINT "//html/body/div/*"                         -> Text4  Text5
PRINT "//html/body/div"                           -> <div>Text4</div><p>Text5</p>
PRINT "//html/body/p[@id='p3']"                   -> Text3
PRINT "//html/body/table[@id='table2']/tr[2]/td"  -> 44
SET   "//html/body/p" "AAA"
SET   "//html/body/div/div" "<b>Text4</b>"
COPY  "//html/body/div/div" "//html/body/table[@id='table2']/tr[2]/td"
```

## Design

### 1. Tree model and parser (`Core/Dom`, `Core/Parsing`)

`HtmlParser` is a single-pass parser that keeps open elements on a hand-written stack.
- **Names:** tag and attribute names are case-insensitive and stored in lower case.
- **Void elements:** `img`, `br`, `hr`, `input`, `meta`, … need no closing tag, and `/>` is accepted on any tag.
- **Other content:** comments, `<!DOCTYPE>`, and raw text inside `script`/`style`.
- **Whitespace:** collapsed as in HTML.
- **Errors:** unclosed, mismatched and unexpected closing tags, unterminated tags, attributes and comments, and duplicate attributes are reported with line and column.

A node has no parent pointer, because after COPY a node can have several parents. Instead,
`RefCount` counts how many parents reference it.

### 2. Search by path (`Core/Query`)

The query language is a real XPath subset, compiled into steps and predicate expression trees.
- **Spec syntax:** `//` (root), `/`, `[n]`, `*`, `tag[@attr='value']`.
- **Extra axes and node tests:** `//` at any level, `..`, `.`, `text()`, `node()`, and `@attr` / `@*` as results.
- **Predicates:** `= != < <= > >=`, `and` / `or` / `not()`, `+ - * div mod`.
- **Functions:** `position()`, `last()`, `count()`, `contains()`, `starts-with()`, `ends-with()`, `string-length()`, `normalize-space()`, `string()`, `number()`, `name()`.

You can compare results with http://xpather.com. Each result is a `NodePath`: the node plus the
chain of ancestors it was reached through. That identifies a location even when nodes are shared.
Results are always in document order, without duplicates.

### 3. Parallel search

For `//` steps, the subtrees below the context nodes are split top-down into a plan, until there
are about 4 independent subtrees per thread.
- Worker threads take subtrees from a shared `Interlocked` counter, and each writes into its own result slot, so no locks are needed.
- The slots are merged by walking the plan, which restores document order in O(n) without sorting.
- Other steps process chunks of context nodes in parallel.

`BENCH` checks that parallel and sequential results are identical. Measured on 30 000 sections
(8 threads): `//td[. > 1000]` ×2.7, `//p[contains(., '99')]` ×3.5.

### 4. Modifying nodes (SET)

Only the targeted nodes are changed; the tree is never rebuilt.
- The fragment is parsed and every target is validated before anything changes, so a failing SET leaves the document untouched.
- Matches nested inside another match are skipped.

### 5. Copying nodes (COPY): shallow copy and copy-on-write

COPY does not parse HTML or duplicate nodes. The target references the source's existing
subtrees, and their `RefCount` is incremented.

Every modification gets its node through `TreeEditor.GetWritable`. It walks from the root to the
location and replaces each shared node on the way (`RefCount > 1`) with a private copy that still
references the same children. Only the path to the change is deep-copied; everything else stays
shared. `STATS` and `TREE` show the effect.

### 6. Archive (`Core/Compression`, `Core/Archive`)

A `.hca` file holds the document tree and every local file referenced by a `src` attribute
(for example `<img src="img_girl.bmp">`).
- **Compression:** LZSS (64 KB window, hash chains) followed by canonical Huffman coding (tree built with a min-heap). Both are hand-written, with a CRC-32 integrity check.
- **Tree format:** a node table written in post-order. Subtrees shared by COPY stay shared after loading, and cycles cannot occur.
- **Safety:** extraction rejects path traversal, and corrupt archives are reported.

### 7. Visualization (optional): `src/HtmlCrawler.Viewer`

A WinForms program with a small layout engine.
- **Layout:** block flow, word wrapping, tables with 1px cell borders, `<a>` as blue underlined text, `<img>` for BMP files.
- **GDI:** text is measured and drawn with GDI (`TextRenderer`).
- **Usage:** it opens `.html` and `.hca` files, and the console's `VIEW` command opens the current document in it.

The window has two panes:
- **Rendered page (left):** the document as drawn by the layout engine.
- **Document tree (right):** a graphical diagram of the tree on a dark canvas.
  - Nodes are colour-coded cards (structure, containers, text content, tables, links, images, text) joined by curved connectors.
  - Mouse wheel zooms, dragging pans, double-click fits the tree to the window.
  - Nodes shared after COPY have a dashed outline and a `shared xN` badge.
- **Linked selection:** clicking a node in either pane highlights it in the other and puts its XPath in the query box.
- **XPath box:** `Find` makes the matches glow in the tree and highlights them on the page. `Try` lists ready-made queries.

The viewer has built-in examples (menu **Examples**, or a command-line argument):

```
HtmlCrawler.Viewer.exe                        the assignment's document (shown by default)
HtmlCrawler.Viewer.exe --example=copy         the same document after two COPY commands (shared nodes)
HtmlCrawler.Viewer.exe --example=showcase     a richer page: headings, list, table, links, image
HtmlCrawler.Viewer.exe <file.html | file.hca>
```

## Project layout

| Path | Contents |
| --- | --- |
| `src/HtmlCrawler.Core/Collections` | `MyList`, `MyStack`, `MyQueue`, `StringMap` (hash table), `IntSet`, `MinHeap`, `Sorter` |
| `src/HtmlCrawler.Core/Text` | `Txt` string helpers, `TextBuilder` |
| `src/HtmlCrawler.Core/Dom` | `HtmlNode`, `HtmlDocument`, `HtmlWriter`, `TreeEditor` (SET/COPY), `TreeStats` |
| `src/HtmlCrawler.Core/Parsing` | `HtmlParser` |
| `src/HtmlCrawler.Core/Query` | XPath parser, evaluator, parallel evaluator |
| `src/HtmlCrawler.Core/Compression` | `Lzss`, `Huffman`, `Crc32`, `Compressor` |
| `src/HtmlCrawler.Core/Archive` | `HtmlArchive`, `TreeSerializer` |
| `src/HtmlCrawler.Cli` | Console front end (`HtmlCrawler.exe`) |
| `src/HtmlCrawler.Viewer` | GDI viewer (Windows) |
| `tests/HtmlCrawler.Tests` | xUnit tests (95) |
| `samples` | The assignment's document, its `img_girl.bmp`, and a broken document |
