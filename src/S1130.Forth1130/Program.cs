using S1130.Forth1130;

// Builds the FORTH card decks and cartridge from the transcriptions.
//   S1130.Forth1130 deck <project folder>              writes Original/FORTH.asm (the 80-column source cards)
//   S1130.Forth1130 cart <project folder> <file.dsk> [Original|Restored]
//                                                      writes cartridge 3333 with Original/ (default) or Restored/FO.FO.txt on it
//   S1130.Forth1130 job <project folder> <deck.txt>    writes the original job: assemble, STORECI and XEQ FORTX
if (args.Length == 2 && args[0] == "deck")
{
	var folder = args[1];
	var listing = ListingTranscript.Load(Path.Combine(folder, "Original", "forth-listing.txt"));
	var path = Path.Combine(folder, "Original", "FORTH.asm");
	File.WriteAllLines(path, ForthDecks.SourceCards(listing));
	Console.WriteLine($"Wrote {path}");
	return 0;
}

if (args.Length is 3 or 4 && args[0] == "cart" && (args.Length == 3 || args[3] is "Original" or "Restored"))
{
	var folder = args[1];
	var listing = ListingTranscript.Load(Path.Combine(folder, "Original", "forth-listing.txt"));
	var source = File.ReadAllLines(Path.Combine(folder, args.Length == 4 ? args[3] : "Original", "FO.FO.txt"));
	File.WriteAllBytes(args[2], ForthCartridge.Build(source, ForthCartridge.EbcdicTable(listing)));
	Console.WriteLine($"Wrote {args[2]}");
	return 0;
}

if (args.Length == 3 && args[0] == "job")
{
	var listing = ListingTranscript.Load(Path.Combine(args[1], "Original", "forth-listing.txt"));
	File.WriteAllLines(args[2], ForthDecks.StoreAndRunJob(listing));
	Console.WriteLine($"Wrote {args[2]}");
	return 0;
}

Console.Error.WriteLine("usage: S1130.Forth1130 deck <project folder>");
Console.Error.WriteLine("       S1130.Forth1130 cart <project folder> <file.dsk> [Original|Restored]");
Console.Error.WriteLine("       S1130.Forth1130 job <project folder> <deck.txt>");
return 1;
