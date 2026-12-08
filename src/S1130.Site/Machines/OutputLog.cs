using System.Text;

namespace S1130.Site.Machines;

/// <summary>
/// Text a device has produced, read by position so pollers get only what is new. Torn-off text and,
/// past <see cref="MaxChars"/>, the oldest text are dropped; positions keep counting from the start.
/// Not thread safe: <see cref="MachineHost"/> guards it with its lock.
/// </summary>
public sealed class OutputLog(int maxChars = OutputLog.MaxChars)
{
	public const int MaxChars = 2_000_000;

	private readonly StringBuilder _text = new();
	private long _start;													// characters dropped from the front

	public void Append(string text)
	{
		_text.Append(text);
		var excess = _text.Length - maxChars;
		if (excess > 0)
		{
			_text.Remove(0, excess);
			_start += excess;
		}
	}

	/// <summary>Text from position <paramref name="since"/> on (0 = from the start).</summary>
	public PrintoutChunk Read(long since)
	{
		var start = Math.Clamp(since, _start, _start + _text.Length);
		var text = _text.ToString((int)(start - _start), (int)(_start + _text.Length - start));
		return new PrintoutChunk(start, text, start + text.Length);
	}

	/// <summary>Tears off the output: later reads start after everything so far.</summary>
	public void Clear()
	{
		_start += _text.Length;
		_text.Clear();
	}
}
