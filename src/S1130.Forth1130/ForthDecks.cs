namespace S1130.Forth1130;

/// <summary>Job decks for assembling FORTH under DMS.</summary>
public static class ForthDecks
{
	public static string OriginalListingPath => Path.Combine(AppContext.BaseDirectory, "Original", "forth-listing.txt");

	/// <summary>The FORTH source cards, ABS through END.</summary>
	public static IReadOnlyList<string> SourceCards(IReadOnlyList<ListingLine> listing) => listing.Select(l => l.Card).ToList();

	/// <summary>
	/// // JOB, // ASM *LIST ALL and the source. <paramref name="jobCartridges"/> is the text of the
	/// // JOB card from column 7 on (the original used logical drive 1 = cartridge 3333).
	/// </summary>
	public static IReadOnlyList<string> AssembleJob(IReadOnlyList<ListingLine> listing, string jobCartridges = "")
	{
		var cards = new List<string> { ("// JOB" + jobCartridges).TrimEnd(), "// ASM", "*LIST ALL" };
		cards.AddRange(SourceCards(listing));
		return cards;
	}

	/// <summary>The // JOB card of the original listing: logical drive 1 is cartridge 3333 (columns 16-19).</summary>
	public const string JobCartridges = "         3333";

	/// <summary>
	/// The original job: assemble FORTH, then // DUP *DELETE FORTX and *STORECI1 WS UA FORTX (as on
	/// the last page of the listing), then // XEQ FORTX. Cartridge 3333 must be on a drive.
	/// </summary>
	public static IReadOnlyList<string> StoreAndRunJob(IReadOnlyList<ListingLine> listing)
	{
		var cards = AssembleJob(listing, JobCartridges).ToList();
		cards.Add("// DUP");
		cards.Add("*DELETE             FORTX");
		cards.Add("*STORECI1   WS  UA  FORTX");
		cards.Add("// XEQ FORTX");
		return cards;
	}
}
