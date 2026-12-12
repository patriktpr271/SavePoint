using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SavePoint.BusinessLogic.Services.Moderation
{
	/// <summary>
	/// Built-in English and Hungarian word list. It runs before (and without) the moderation API, so the obvious
	/// cases never leave the server and Hungarian insults are caught even if the API misses them.
	/// <para>
	/// The text is normalized first: lower case, accents removed (köcsög → kocsog), common leetspeak undone
	/// (sh1t, a$$), anything that isn't a letter becomes a space, and letters typed one by one are joined
	/// (f.u.c.k, f u c k). Each entry matches its letters repeated any number of times (fuuuck), but a doubled
	/// letter in an entry must stay doubled, so "nigger" doesn't match the country Niger.
	/// </para>
	/// Entry syntax: <c>word</c> matches the whole word, <c>word*</c> a word that starts with it,
	/// <c>*word*</c> anywhere (also inside other words), and spaces match across words.
	/// </summary>
	public static class BlockedWordFilter
	{
		// Keep entries in the normalized form: lower case ASCII, no accents.
		// Prefer whole words or prefixes; use *contains* only where no ordinary word contains the letters.
		private static readonly string[] Entries =
		{
			// English
			// Not listed on purpose: "ass", "dick", "cock", "chink" (Kick-Ass, Moby Dick, rooster, "a chink in the armour");
			// "cunt" only as a word start (Scunthorpe). The moderation API covers the context-dependent cases.
			"*fuck*", "cunt*", "*nigger*", "nigga*", "*faggot*", "*cocksucker*",
			"shit*", "bullshit*", "asshole*", "arsehole*", "bitch*", "bastard*", "slut*", "whore*",
			"dickhead*", "pussy", "pussies", "twat*", "wank*", "jerkoff*",
			"fag", "fags", "retard*", "kike*", "spic", "spics", "tranny", "trannies",
			"rape", "rapist*", "porn*", "kys", "kill yourself", "kill urself",
			// Hungarian
			"*kurva*", "*fasz*", "geci*", "picsa*", "pina", "pinak", "pinaja", "pinat",
			"buzi", "buzis*", "buzik*", "buzerans*", "buzeral*", "kocsog*", "seggfej*", "seggarc*", "segglyuk*",
			"baszd*", "baszod*", "baszni*", "baszott*", "baszas*", "baszik*", "baszom*", "basztad*", "megbasz*", "kibasz*",
			"elbasz*", "szar", "szarok", "szaros*", "szarhazi*", "szarfej*", "ribanc*", "lotyo*", "nyomorek*",
			"cigo", "cigok", "dogolj*",
		};

		private static readonly Regex Pattern = Build(Entries);

		/// <summary>Whether the text contains a blocked word.</summary>
		public static bool ContainsBlockedWord(string? text)
		{
			if (string.IsNullOrWhiteSpace(text))
				return false;
			return Pattern.IsMatch(Normalize(text));
		}

		/// <summary>Lower case, no accents, leetspeak undone, separators collapsed, spelled-out letters joined.</summary>
		public static string Normalize(string text)
		{
			var decomposed = text.ToLowerInvariant().Normalize(NormalizationForm.FormD);
			var sb = new StringBuilder(decomposed.Length);
			foreach (var c in decomposed)
			{
				if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
					continue;
				var mapped = c switch
				{
					'0' => 'o',
					'1' or '!' or '|' => 'i',
					'3' => 'e',
					'4' or '@' => 'a',
					'5' or '$' => 's',
					'7' => 't',
					_ => c,
				};
				sb.Append(mapped is >= 'a' and <= 'z' ? mapped : ' ');
			}

			var tokens = sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
			var result = new List<string>(tokens.Length);
			var spelled = new StringBuilder();
			foreach (var token in tokens)
			{
				if (token.Length == 1)
				{
					spelled.Append(token);
					continue;
				}
				FlushSpelled(spelled, result);
				result.Add(token);
			}
			FlushSpelled(spelled, result);
			return string.Join(' ', result);
		}

		private static void FlushSpelled(StringBuilder spelled, List<string> result)
		{
			if (spelled.Length == 0)
				return;
			if (spelled.Length >= 3)
			{
				result.Add(spelled.ToString());
			}
			else
			{
				// One or two lone letters are just words like "a" or "I".
				result.AddRange(spelled.ToString().Select(c => c.ToString()));
			}
			spelled.Clear();
		}

		private static Regex Build(IEnumerable<string> entries)
		{
			var alternatives = entries.Select(entry =>
			{
				var leading = entry.StartsWith('*');
				var trailing = entry.EndsWith('*');
				var core = LetterPattern(entry.Trim('*'));
				var start = leading ? string.Empty : "(?<![a-z])";
				var end = trailing ? string.Empty : "(?![a-z])";
				return start + core + end;
			});
			return new Regex(string.Join('|', alternatives), RegexOptions.CultureInvariant | RegexOptions.Compiled);
		}

		/// <summary>"nigger" → n+i+g{2,}e+r+: any letter may repeat, a doubled letter must stay doubled.</summary>
		private static string LetterPattern(string word)
		{
			var sb = new StringBuilder();
			var i = 0;
			while (i < word.Length)
			{
				var c = word[i];
				var run = 1;
				while (i + run < word.Length && word[i + run] == c)
					run++;

				if (c == ' ')
					sb.Append(" +");
				else if (run == 1)
					sb.Append(c).Append('+');
				else
					sb.Append(c).Append('{').Append(run).Append(",}");
				i += run;
			}
			return sb.ToString();
		}
	}
}
