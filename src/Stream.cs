using System;
using System.Collections.Generic;
using System.Globalization;
using System.Collections;


namespace sweepnet
{
    internal readonly record struct PendingRevisionRange(int Min, int Max)
    {
        internal bool Includes(int count) => count >= Min && (Max == 0 || count <= Max);
    }

    internal readonly record struct EditAgeLimits(int FirstDays, int LatestDays)
    {
        internal bool Includes(string first, string latest, DateTimeOffset now)
        {
            bool Within(string timestamp, int days) => days <= 0 ||
                (DateTimeOffset.TryParse(timestamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date) &&
                 (now - date).TotalDays <= days);
            return Within(first, FirstDays) && Within(latest, LatestDays);
        }
    }

    public static class StreamConfig
    {
        private static Hashtable h = new Hashtable();
        public static List<String> list = new List<string>();

        public static void LoadDefault(){
            h["mode"] = "1";//режим

            h["ns"] = "0|6|10|14";
            h["art"] = "1";//статьи
            h["redir"] = "1";//перенаправления
            h["max_diff"] = "0";
            h["max_first_days"] = "0";
            h["max_latest_days"] = "0";
            h["min_pending_revisions"] = "0";
            h["max_pending_revisions"] = "0";
            h["dir"] = "";//0 - older, 1 - newer, [2 - auto]
            h["show_articles"] = "1";
            h["show_diffs"] = "1";

            // mode 0


            // mode 1
            h["smode_1"] = "0";//подрежим
            h["start_1"] = "";//стартовый timestamp
            h["category"] = "";//название категории
            h["wiki_project"] = "";
            h["wiki_project_other_ns"] = "1";
            h["technical_edit_criteria"] = ((int)TechnicalEditOptions.Default.Changes).ToString(CultureInfo.InvariantCulture);
            h["technical_edit_symbols"] = "1";
            h["technical_edit_revisions"] = "1";
            h["technical_edit_schema"] = "1";
            h["technical_templates"] = h["technical_categories"] = h["technical_files"] = "1";

            //mode 2
            h["smode_2"] = "0";//подрежим
            h["start_2"] = "";//стартовый timestamp

            //mode 3

            //mode 4
            h["smode_4"] = "0";
            h["user"] = "";
            h["user_time"] = "";
        }

        public static void LoadOptions()
        {
            try
            {
                LoadDefault();
                Tools.StringsToHashTable(h, Properties.Settings.Default.config_n, Properties.Settings.Default.config_v, "|||||||||");
                int schema = GetOptionInt("technical_edit_schema");
                if (schema < 3)
                {
                    var rules = TechnicalEditFilter;
                    var changes = rules.Changes;
                    if (schema < 2)
                    {
                        const TechnicalChange original = TechnicalChange.Template | TechnicalChange.Category |
                            TechnicalChange.File | TechnicalChange.Wikilinks | TechnicalChange.Punctuation | TechnicalChange.Symbols;
                        if (changes == original) changes |= TechnicalChange.RemoveTemplate;
                        if (rules.Includes(TechnicalChange.Wikilinks)) changes |= TechnicalChange.RemoveLink;
                    }
                    if (rules.Includes(TechnicalChange.Punctuation)) changes |= TechnicalChange.RemovePunctuation;
                    if (rules.Includes(TechnicalChange.Symbols)) changes |= TechnicalChange.RemoveSymbols;
                    TechnicalEditFilter = rules with { Changes = changes };
                }
            }
            catch
            {
            }
        }
        public static void SaveOptions()
        {
            try
            {
                if (!Version.single)
                    return;
                String n = Tools._GetHashTableKeys(h, "|||||||||"), v = Tools._GetHashTableValues(h, "|||||||||");

                Properties.Settings.Default.config_n = n;
                Properties.Settings.Default.config_v = v;
                Properties.Settings.Default.Save();
            }
            catch
            {
            }
        }

        public static String GetOption(String name)
        {
            try
            {
                return (String)(h[name]);
            }
            catch { return ""; }
        }

        public static int GetOptionInt(String name)
        {
            try
            {
                return Convert.ToInt32((String)(h[name]));
            }
            catch { return int.MinValue; }
        }

        public static long GetOptionLong(String name)
        {
            try
            {
                return Convert.ToInt64((String)(h[name]));
            }
            catch { return long.MinValue; }
        }

        public static bool IsValidDate(String t)
        {
            try
            {
                DateTime dt = ParseDate(t);
                if (dt.Year < 2000 || dt.Year > DateTime.Now.Year + 1) { return false; }
                return true;
            }
            catch { return false; }
        }

        public static void SetOption(String name, String value)
        {
            h[name] = value;
        }
        public static void SetOption(String name, int value)
        {
            h[name] = value + "";
        }

        /*
         * Функции быстрого доступа
         * к параметрам
         * */

        public static int GetMode()
        {
            return GetOptionInt("mode");
        }

        public static WorkMode GetWMode()
        {
            switch (GetOptionInt("mode"))
            {
                case 0: return WorkMode.RecentChanges;
                case 1: return WorkMode.DatedArticles;
                case 2: return WorkMode.UnreviewedArticles;
                case 3: return WorkMode.List;
                case 4: return WorkMode.Contribution;
                default: return WorkMode.None;
            }
        }

        public static String GetNamespaces()
        {
            return GetOption("ns").Replace('.','|');
        }

        public static String GetParamRedir()
        {
            bool art = GetOptionInt("art")==1 ? true : false;
            bool redir = GetOptionInt("redir") == 1 ? true : false;
            if (art == true && redir == true)
            {
                return "all";
            }
            if (art == true && redir == false)
            {
                return "nonredirects";
            }
            return "redirects";
        }

        public static int GetParamMax()
        {
            int md = GetOptionInt("max_diff");
            if (md == 0) { return 100000000; }
            else { return md; }
        }

        public static string GetDirection()
        {
            return (GetOptionInt("dir") == 0 ? "older" : (GetOptionInt("dir") == 1?"newer":"auto"));
        }

        public static bool IsArticlesEnabled()
        {
            return GetOptionInt("show_articles") == 1;
        }

        public static bool IsDiffsEnabled()
        {
            return GetOptionInt("show_diffs") == 1;
        }

        public static String GetParamCategory()
        {
            return GetOption("category");
        }

        public static string GetStart_1()
        {
            return GetOption("start_1");
        }

        public static string GetStart_2()
        {
            return GetOption("start_2");
        }

        public static string GetStart_4()
        {
            return GetOption("user_time");
        }

        internal const int PendingMarkupAddition = 6;
        internal const int PendingDisambiguation = 7;
        internal const int PendingWikiProject = 8;
        internal const int PendingStabilized = 9;

        internal static EditAgeLimits EditAges
        {
            get => new(Math.Max(0, GetOptionInt("max_first_days")), Math.Max(0, GetOptionInt("max_latest_days")));
            set
            {
                SetOption("max_first_days", value.FirstDays);
                SetOption("max_latest_days", value.LatestDays);
            }
        }

        internal static PendingRevisionRange PendingRevisions
        {
            get => new(Math.Max(0, GetOptionInt("min_pending_revisions")), Math.Max(0, GetOptionInt("max_pending_revisions")));
            set
            {
                SetOption("min_pending_revisions", value.Min);
                SetOption("max_pending_revisions", value.Max);
            }
        }

        internal static TechnicalEditOptions TechnicalEditFilter
        {
            get
            {
                TechnicalEditOptions defaults = TechnicalEditOptions.Default;
                return new(
                    int.TryParse(GetOption("technical_edit_criteria"), out int mask) && (mask & ~(int)TechnicalChange.All) == 0
                        ? (TechnicalChange)mask : defaults.Changes,
                    int.TryParse(GetOption("technical_edit_symbols"), out int limit) && limit > 0 ? limit : defaults.MaxSymbols,
                    Math.Max(1, GetOptionInt("technical_edit_revisions")),
                    Math.Clamp(GetOptionInt("technical_templates"), 1, 5),
                    Math.Clamp(GetOptionInt("technical_categories"), 1, 5),
                    Math.Clamp(GetOptionInt("technical_files"), 1, 5));
            }
            set
            {
                SetOption("technical_edit_schema", 3);
                SetOption("technical_templates", value.MaxTemplates);
                SetOption("technical_categories", value.MaxCategories);
                SetOption("technical_files", value.MaxFiles);
                SetOption("technical_edit_criteria", (int)value.Changes);
                SetOption("technical_edit_symbols", value.MaxSymbols);
                SetOption("technical_edit_revisions", value.MaxEdits);
            }
        }

        public static int GetSubmode_1()
        {
            return GetOptionInt("smode_1");
        }

        public static int GetSubmode_2()
        {
            return GetOptionInt("smode_2");
        }

        public static int GetSubmode_3()
        {
            return GetOptionInt("smode_3");
        }

        public static int GetSubmode_4()
        {
            return GetOptionInt("smode_4");
        }

        private static readonly string[] DateFormats = { "dd.MM.yyyy", "dd.MM.yyyy HH:mm", "dd.MM.yyyy HH:mm:ss" };

        public static DateTime ParseDate(string date) =>
            DateTime.TryParseExact(date, DateFormats, CultureInfo.InvariantCulture,
                DateTimeStyles.AllowWhiteSpaces, out DateTime value) ? value : DateTime.MinValue;

        public static DateTime GetDateFromMode1()
        {
            return ParseDate(GetOption("start_1"));
        }

        public static String GetUser()
        {
            return GetOption("user");
        }

        public static String GetParamArticle()
        {
            return GetOption("article");
        }

        public static DateTime GetDateFromMode4()
        {
            return ParseDate(GetStart_4());
        }
    }

  
}
