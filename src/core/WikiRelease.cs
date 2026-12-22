using System;
using System.Text.RegularExpressions;

namespace sweepnet
{
    internal static partial class WikiRelease
    {
        private const string Article = "Википедия:Sweep-Net";
        internal const string ArticleUrl = "https://ru.wikipedia.org/wiki/" + Article;

        internal static System.Version Latest()
        {
            using var site = new MediaWikiSite("https://ru.wikipedia.org/w/api.php");
            site.Discover();
            var revision = site.ReadRevision("titles=" + MediaWikiSite.Encode(Article) + "&rvlimit=1");
            return ReadVersion(revision.Text) ??
                throw new InvalidOperationException("The release version is missing from the Wikipedia page.".T());
        }

        [GeneratedRegex(@"^[ \t]*\|[ \t]*(?:последняя[ \t]+версия|latest_release_version)[ \t]*=[ \t]*([0-9]+\.[0-9]+(?:\.[0-9]+){0,2})[ \t]*\r?$",
            RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex ReleaseField();

        internal static System.Version ReadVersion(string wikitext) =>
            System.Version.TryParse(ReleaseField().Match(wikitext).Groups[1].Value, out var version) ? version : null;

        internal static int CompareToInstalled(System.Version published) => CompareToVersion(published, Version.Release);

        internal static int CompareToVersion(System.Version published, string installed)
        {
            string[] parts = installed.Split('-', 2);
            var current = System.Version.Parse(parts[0]);
            int comparison = Normalize(published).CompareTo(Normalize(current));
            return comparison == 0 && parts.Length > 1 ? 1 : comparison;

            static System.Version Normalize(System.Version version) =>
                new(version.Major, version.Minor, Math.Max(0, version.Build), Math.Max(0, version.Revision));
        }
    }
}
