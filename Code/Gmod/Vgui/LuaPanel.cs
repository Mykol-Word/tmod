using System;

// which side of its parent a panel sticks to, numbered as in gmod
public enum PanelDock
{
	None,
	Fill,
	Left,
	Right,
	Top,
	Bottom
}

// distances from the four sides of a panel
public readonly record struct Sides( float Left, float Top, float Right, float Bottom );

// a rectangle of gmod's menus as lua holds it, which scripts give looks and behaviour
public sealed class LuaPanel : LuaUserdata
{
	// the functions the engine calls on panels
	private static readonly string[] HOOKS =
	{
		"Paint", "Think", "PerformLayout", "PaintOver", "AnimationThink", "ApplySchemeSettings", "TestHover", "AllowInput",
		"OnChildAdded", "OnChildRemoved", "OnRemove", "OnSizeChanged", "OnScreenSizeChanged",
		"OnCursorEntered", "OnCursorExited", "OnCursorMoved", "OnMousePressed", "OnMouseReleased", "OnMouseWheeled",
		"OnFocusChanged", "OnGetFocus", "OnLoseFocus", "OnKeyCodeTyped", "OnKeyCodePressed", "OnKeyCodeReleased", "OnTextChanged"
	};

	private const int FULL = 255;
	private const int MIDDLE_LEFT = 4;
	private const int START_WIDTH = 64;
	private const int START_HEIGHT = 24;

	// the kind of panel this is to the engine, like Label
	public string ClassName { get; init; } = "Panel";
	public string Name { get; set; } = "";
	public LuaTable Table { get; } = new();

	// one bit for each of the hooks that the engine has been told about
	private uint ready_hooks;

	public LuaPanel Parent { get; set; }
	public List<LuaPanel> Children { get; } = new();

	public float X { get; set; }
	public float Y { get; set; }
	public float Width { get; set; } = START_WIDTH;
	public float Height { get; set; } = START_HEIGHT;
	public float LowestWidth { get; set; }
	public float LowestHeight { get; set; }

	// panels with a higher number are in front of others
	public int Z { get; set; }

	public PanelDock Dock { get; set; }
	public Sides Margin { get; set; }
	public Sides Padding { get; set; }

	public bool IsVisible { get; set; } = true;
	public bool IsEnabled { get; set; } = true;
	public bool TakesMouse { get; set; } = true;
	public bool TakesKeyboard { get; set; }
	public bool IsPopup { get; set; }
	public bool IsModal { get; set; }
	public bool StaysAtBack { get; set; }
	public bool IsOnTop { get; set; }
	public bool IsPaintedManually { get; set; }
	public bool IsUnclipped { get; set; }
	public bool HasBackground { get; set; }
	public bool IsWorldClicker { get; set; }
	public bool IsRemoved { get; set; }
	public float Alpha { get; set; } = FULL;
	public string Cursor { get; set; } = "none";

	public bool NeedsLayout { get; set; } = true;
	public bool NeedsScheme { get; set; } = true;
	public bool IsLayingOut { get; set; }

	// what text panels show
	public string Text { get; set; } = "";
	public string Font { get; set; } = "Default";
	public Paint Colour { get; set; } = new( FULL, FULL, FULL );
	public Paint Background { get; set; } = new( 0, 0, 0, 0 );
	public (float Distance, Paint Colour) Shadow { get; set; }
	public int Alignment { get; set; } = MIDDLE_LEFT;
	public float InsetX { get; set; }
	public float InsetY { get; set; }
	public bool IsWrapped { get; set; }

	// what a text entry is being edited with, or null for other panels
	public TextEditor Editor { get; init; }

	// what a rich text panel shows, or null for other panels
	public RichText Rich { get; init; }

	// the web page shown on a panel for those, or null for other panels
	public WebView Web { get; set; }

	// a picture shown over the whole panel, like an avatar
	public LuaMaterial Image { get; set; }

	public override string Kind => "Panel";

	public bool IsText => ClassName is "Label" or "Button" or "CheckButton" or "URLLabel";

	public override bool TryGet( in LuaValue key, out LuaValue value )
	{
		value = Table.Get( key );

		if ( !value.IsNil )
			return true;

		if ( key.String?.Text is not ("x" or "y") )
			return false;

		value = key.String.Text == "x" ? X : Y;
		return true;
	}

	public override bool TrySet( in LuaValue key, in LuaValue value )
	{
		if ( value.IsNumber && key.String?.Text == "x" )
			X = (int)value.Number;
		else if ( value.IsNumber && key.String?.Text == "y" )
			Y = (int)value.Number;
		else
			Table.Set( key, value );

		if ( value.Reference is LuaFunction && key.String is { } name && Array.IndexOf( HOOKS, name.Text ) is >= 0 and var index )
			ready_hooks |= 1u << index;

		return true;
	}

	// tells the engine about the functions a script put in the panel's table, and has it style the panel again
	public void Prepare()
	{
		NeedsScheme = true;

		for ( var i = 0; i < HOOKS.Length; i++ )
		{
			if ( Table[HOOKS[i]].Reference is LuaFunction )
				ready_hooks |= 1u << i;
		}
	}

	// returns true if the engine calls a function of this panel, which gmod's own scripts rely on it not doing too early
	public bool IsHookReady( string name )
	{
		return (ready_hooks & 1u << Array.IndexOf( HOOKS, name )) != 0;
	}

	// returns true if this is somewhere inside another panel
	public bool IsInside( LuaPanel other )
	{
		for ( var panel = Parent; panel is not null; panel = panel.Parent )
		{
			if ( panel == other )
				return true;
		}

		return false;
	}

	// returns where the top left corner is on the screen, which for popups does not depend on their parent
	public (float X, float Y) GetOrigin()
	{
		var (x, y) = (X, Y);

		for ( var panel = this; !panel.IsPopup && panel.Parent is not null; panel = panel.Parent )
		{
			x += panel.Parent.X;
			y += panel.Parent.Y;
		}

		return (x, y);
	}

	// returns the popup this is in, itself if it is one, or null
	public LuaPanel FindPopup()
	{
		var panel = this;

		while ( panel is not null && !panel.IsPopup )
		{
			panel = panel.Parent;
		}

		return panel;
	}

	// returns the children from back to front
	public IEnumerable<LuaPanel> GetOrdered()
	{
		return Children.OrderBy( child => child.Z );
	}
}
