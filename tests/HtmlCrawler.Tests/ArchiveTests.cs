using System;
using System.IO;
using HtmlCrawler.Core.Archive;
using HtmlCrawler.Core.Compression;
using HtmlCrawler.Core.Dom;
using HtmlCrawler.Core.Query;

namespace HtmlCrawler.Tests
{
    public class ArchiveTests : IDisposable
    {
        private readonly string dir = Path.Combine(Path.GetTempPath(), "hc-tests-" + Guid.NewGuid().ToString("N"));

        public ArchiveTests()
        {
            Directory.CreateDirectory(dir);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(dir, true);
            }
            catch (IOException)
            {
            }
        }

        public static TheoryData<byte[]> Inputs()
        {
            var random = new Random(42);
            var noise = new byte[20000];
            random.NextBytes(noise);
            var repetitive = new byte[50000];
            for (int i = 0; i < repetitive.Length; i++)
            {
                repetitive[i] = (byte)("abcabcabd"[i % 9] + (i / 5000));
            }

            return new TheoryData<byte[]>
            {
                Array.Empty<byte>(),
                new byte[] { 7 },
                new byte[1000],
                System.Text.Encoding.UTF8.GetBytes(Samples.Html),
                noise,
                repetitive,
            };
        }

        [Theory]
        [MemberData(nameof(Inputs))]
        public void LzssRoundTrips(byte[] data) => Assert.Equal(data, Lzss.Decompress(Lzss.Compress(data), data.Length));

        [Theory]
        [MemberData(nameof(Inputs))]
        public void HuffmanRoundTrips(byte[] data) => Assert.Equal(data, Huffman.Decode(Huffman.Encode(data)));

        [Theory]
        [MemberData(nameof(Inputs))]
        public void CompressorRoundTrips(byte[] data) => Assert.Equal(data, Compressor.Decompress(Compressor.Compress(data)));

        [Fact]
        public void CompressionReducesSize()
        {
            byte[] html = System.Text.Encoding.UTF8.GetBytes(Samples.Html + Samples.Html + Samples.Html);
            Assert.True(Compressor.Compress(html).Length < html.Length / 2);
        }

        [Fact]
        public void CorruptDataIsDetected()
        {
            byte[] packed = Compressor.Compress(System.Text.Encoding.UTF8.GetBytes(Samples.Html));
            packed[packed.Length / 2] ^= 0x55;
            Assert.ThrowsAny<Exception>(() => Compressor.Decompress(packed));
        }

        [Fact]
        public void ArchiveWithImageRoundTrips()
        {
            string html = Path.Combine(dir, "page.html");
            File.WriteAllText(html, Samples.Html);
            var image = new byte[3000];
            for (int i = 0; i < image.Length; i++)
            {
                image[i] = (byte)(i % 13);
            }

            File.WriteAllBytes(Path.Combine(dir, "img_girl.bmp"), image);

            HtmlDocument doc = HtmlDocument.Load(html);
            string archive = Path.Combine(dir, "page.hca");
            HtmlArchive.Report saved = HtmlArchive.Save(doc, archive);
            Assert.Equal(new[] { "img_girl.bmp" }, saved.Resources.ToArray());
            Assert.True(HtmlArchive.IsArchive(archive));
            Assert.False(HtmlArchive.IsArchive(html));

            string extract = Path.Combine(dir, "out");
            HtmlDocument loaded = HtmlArchive.Load(archive, out HtmlArchive.Report report, extract);
            Assert.Equal(doc.ToHtml(), loaded.ToHtml());
            Assert.Equal(image, File.ReadAllBytes(Path.Combine(extract, "img_girl.bmp")));
            Assert.Equal(Path.Combine(extract, "page.html"), loaded.SourcePath);
        }

        [Fact]
        public void SharedSubtreesStaySharedAfterLoading()
        {
            HtmlDocument doc = HtmlDocument.Parse(Samples.Html);
            TreeEditor.Copy(doc, "//table[@id='table2']", "//html/body/div");
            TreeStats before = TreeStats.Compute(doc.Root);

            string archive = Path.Combine(dir, "shared.hca");
            HtmlArchive.Save(doc, archive);
            HtmlDocument loaded = HtmlArchive.Load(archive, out _, Path.Combine(dir, "shared"));
            TreeStats after = TreeStats.Compute(loaded.Root);

            Assert.Equal(before.LogicalNodes, after.LogicalNodes);
            Assert.Equal(before.PhysicalNodes, after.PhysicalNodes);
            Assert.Same(
                XPathEngine.Select(loaded.Root, "//html/body/div/tr[1]")[0].Node,
                XPathEngine.Select(loaded.Root, "//table[@id='table2']/tr[1]")[0].Node);

            // Copy-on-write still works on the loaded tree.
            TreeEditor.Set(loaded, "//html/body/div/tr[1]/td", "X");
            Assert.Equal("33", XPathEngine.Select(loaded.Root, "//table[@id='table2']/tr[1]/td")[0].Value);
        }

        [Fact]
        public void MissingAndRemoteResourcesAreNotArchived()
        {
            string html = Path.Combine(dir, "remote.html");
            File.WriteAllText(html, "<html><img src='http://x.com/a.bmp'/><img src='missing.bmp'/><img src='../up.bmp'/></html>");
            HtmlArchive.Report report = HtmlArchive.Save(HtmlDocument.Load(html), Path.Combine(dir, "remote.hca"));
            Assert.Equal(0, report.Resources.Count);
            Assert.Equal(new[] { "missing.bmp" }, report.Missing.ToArray());
        }
    }
}
