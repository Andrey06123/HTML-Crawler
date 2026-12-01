using System;

namespace HtmlCrawler.Core.Query
{
    /// <summary>How a path query is executed.</summary>
    public sealed class SearchOptions
    {
        public static readonly SearchOptions Sequential = new SearchOptions { Parallel = false };

        /// <summary>Search independent subtrees on several threads.</summary>
        public bool Parallel { get; set; } = true;

        /// <summary>Upper bound of worker threads.</summary>
        public int MaxThreads { get; set; } = Environment.ProcessorCount;

        /// <summary>
        /// The tree is split until there are at least <c>MaxThreads * WorkItemsPerThread</c> independent
        /// subtrees (or the tree cannot be split further), which keeps the threads evenly loaded.
        /// </summary>
        public int WorkItemsPerThread { get; set; } = 4;
    }
}
