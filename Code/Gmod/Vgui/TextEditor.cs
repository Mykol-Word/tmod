using System;

// the text of a text entry while it is typed into
public sealed class TextEditor
{
	private const int MAX_UNDO = 64;

	private readonly Stack<(string Text, int Caret)> undo = new();

	public string Text { get; private set; } = "";
	public int Caret { get; private set; }

	// where the selection starts, with the caret at its other end
	public int Anchor { get; private set; }
	public bool IsMultiline { get; set; }
	public int MaxLength { get; set; } = -1;
	public bool SelectsOnFocus { get; set; }

	// how far the text is moved to keep the caret in sight, in pixels
	public float Scroll { get; set; }

	public int Start => Math.Min( Caret, Anchor );
	public int End => Math.Max( Caret, Anchor );
	public string Selected => Text[Start..End];
	public string[] Lines => Text.Split( '\n' );

	public void SetText( string text )
	{
		Text = text;
		Move( Math.Min( Caret, text.Length ), false );
	}

	// puts the caret somewhere, stretching the selection to it if asked
	public void Move( int place, bool is_selecting )
	{
		Caret = Math.Clamp( place, 0, Text.Length );

		if ( !is_selecting )
			Anchor = Caret;
	}

	public void SelectAll()
	{
		Anchor = 0;
		Caret = Text.Length;
	}

	// replaces the selection, dropping what does not fit
	public void Insert( string added )
	{
		if ( !IsMultiline )
			added = added.Replace( "\r", "" ).Replace( "\n", "" );

		if ( MaxLength >= 0 )
			added = added[..Math.Clamp( MaxLength - Text.Length + Selected.Length, 0, added.Length )];

		Save();
		var place = Start + added.Length;
		Text = Text[..Start] + added + Text[End..];
		Move( place, false );
	}

	// removes the selection, or what is next to the caret on one side
	public void Delete( bool is_forward )
	{
		if ( Start == End )
			Anchor = Math.Clamp( Caret + (is_forward ? 1 : -1), 0, Text.Length );

		if ( Start != End )
			Insert( "" );
	}

	// remembers the text to come back to
	public void Save()
	{
		if ( undo.Count < MAX_UNDO )
			undo.Push( (Text, Caret) );
	}

	public void Undo()
	{
		if ( !undo.TryPop( out var last ) )
			return;

		Text = last.Text;
		Move( last.Caret, false );
	}

	// returns the line the caret is on and how far into it
	public (int Line, int Column) FindCaret()
	{
		var before = Text[..Caret];
		return (before.Count( letter => letter == '\n' ), Caret - before.LastIndexOf( '\n' ) - 1);
	}

	// returns the place of a column on a line
	public int FindPlace( int line, int column )
	{
		var lines = Lines;
		line = Math.Clamp( line, 0, lines.Length - 1 );
		return lines.Take( line ).Sum( text => text.Length + 1 ) + Math.Clamp( column, 0, lines[line].Length );
	}
}
