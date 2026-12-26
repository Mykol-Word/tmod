using System;

// gmod's panel class and the functions that make panels
public static class PanelApi
{
	private const int ID = 22;
	private const int FULL = 255;
	private const int MAX_LABEL = 1023;

	// the panels the engine itself has, which every other one is built from
	public static readonly string[] CLASSES = ["Panel", "EditablePanel", "Label", "Button", "CheckButton", "URLLabel", "TextEntry", "RichText", "HTML", "Awesomium", "Chromium", "ModelImage", "AvatarImage", "TGAImage", "AchievementIcon", "PropertySheet", "Divider", "Slider", "ScrollBar", "Frame"];

	public static void Add( ClientLua lua )
	{
		var api = lua.Api;
		var tree = lua.Panels;
		api.AddClass( "Panel", ID );

		api.Add( "vgui.Create", call =>
		{
			var type = call.String( 1 );

			if ( tree.Create( type, call[2].Reference as LuaPanel, call.String( 3, "" ) ) is { } panel )
				return call.Return( panel );

			lua.Warn( $"vgui.Create failed to create the VGUI component ({type})" );
			return call.Return();
		} );
		api.Add( "vgui.GetWorldPanel", call => call.Return( tree.World ) );
		api.Add( "Global.GetHUDPanel", call => call.Return( tree.Hud ) );
		api.Add( "vgui.GetHoveredPanel", call => call.Return( tree.Hovered ) );
		api.Add( "vgui.GetKeyboardFocus", call => call.Return( tree.Focused ) );
		api.Add( "vgui.CursorVisible", call => call.Return( lua.Screen.IsCursorShown ) );
		api.Add( "vgui.IsHoveringWorld", call => call.Return( tree.Hovered is null || tree.Hovered == tree.World ) );
		api.Add( "vgui.FocusedHasParent", call => call.Return( tree.Focused is { } focused && focused.IsInside( Get( call ) ) ) );
		api.Add( "vgui.GetAll", call => call.Return( ToList( tree.All ) ) );
		api.Add( "gui.EnableScreenClicker", call =>
		{
			tree.IsClickerOn = call[1].IsTrue;
			return call.Return();
		} );

		api.Add( "Panel:IsValid", call => call.Return( call[1].Reference is LuaPanel { IsRemoved: false } ) );
		api.Add( "Panel:Valid", call => call.Return( call[1].Reference is LuaPanel { IsRemoved: false } ) );
		api.Add( "Panel:__eq", call => call.Return( call[1].Reference == call[2].Reference ) );

		AddTree( lua );
		AddPlaces( lua );
		AddLooks( lua );
		AddText( lua );
		AddInput( lua );
		WebPanelApi.Add( lua );
	}

	private static LuaPanel Get( LuaCall call )
	{
		return call.Object<LuaPanel>( 1, "Panel" );
	}

	private static LuaTable ToList( IEnumerable<LuaPanel> panels )
	{
		var list = new LuaTable();

		foreach ( var panel in panels.Where( panel => !panel.IsRemoved ) )
		{
			list.Add( panel );
		}

		return list;
	}

	// adds a method that only gives something
	private static void AddGet( LuaApi api, string name, Func<LuaPanel, LuaValue> get )
	{
		api.Add( $"Panel:{name}", call => call.Return( get( Get( call ) ) ) );
	}

	// adds a method that only changes something
	private static void AddSet( LuaApi api, string name, Action<LuaPanel, LuaCall> set )
	{
		api.Add( $"Panel:{name}", call =>
		{
			set( Get( call ), call );
			return call.Return();
		} );
	}

	// adds what is inside what, and which is in front
	private static void AddTree( ClientLua lua )
	{
		var api = lua.Api;
		var tree = lua.Panels;
		AddGet( api, "GetTable", panel => panel.Table );
		AddGet( api, "GetParent", panel => panel.Parent );
		AddGet( api, "GetChildren", panel => ToList( panel.Children ) );
		AddGet( api, "HasChildren", panel => panel.Children.Count > 0 );
		AddGet( api, "ChildCount", panel => panel.Children.Count );
		AddGet( api, "GetClassName", panel => panel.ClassName );
		AddGet( api, "GetName", panel => panel.Name );
		AddGet( api, "GetZPos", panel => panel.Z );
		AddGet( api, "IsMarkedForDeletion", panel => panel.IsRemoved );
		AddGet( api, "__tostring", panel => panel.IsRemoved ? "[NULL Panel]" : $"Panel: [name:{panel.Name}][class:{panel.ClassName}][{panel.X},{panel.Y},{panel.Width},{panel.Height}]" );
		api.Add( "Panel:GetChild", call => call.Return( Get( call ).Children.ElementAtOrDefault( call.Integer( 2 ) ) ) );
		api.Add( "Panel:HasParent", call => call.Return( call[2].Reference is LuaPanel other && Get( call ).IsInside( other ) ) );
		api.Add( "Panel:Find", call =>
		{
			LuaPanel Search( LuaPanel panel, string name )
			{
				return panel.Children.Find( child => child.Name == name ) ?? panel.Children.Select( child => Search( child, name ) ).FirstOrDefault( found => found is not null );
			}

			return call.Return( Search( Get( call ), call.String( 2 ) ) );
		} );

		AddSet( api, "SetName", ( panel, call ) => panel.Name = call.String( 2 ) );
		AddSet( api, "SetParent", ( panel, call ) => tree.SetParent( panel, call[2].Reference as LuaPanel ?? tree.World ) );
		AddSet( api, "ParentToHUD", ( panel, _ ) => tree.SetParent( panel, tree.Hud ) );
		AddSet( api, "SetZPos", ( panel, call ) =>
		{
			panel.Z = call.Integer( 2 );
			PanelTree.Invalidate( panel.Dock == PanelDock.None ? null : panel.Parent );
		} );
		AddSet( api, "Remove", ( panel, _ ) => tree.Remove( panel ) );
		AddSet( api, "MoveToFront", ( panel, _ ) => tree.MoveToFront( panel ) );
		AddSet( api, "MoveToBack", ( panel, _ ) => tree.MoveToBack( panel ) );
		AddSet( api, "MakePopup", ( panel, _ ) => tree.MakePopup( panel ) );
		AddSet( api, "DoModal", ( panel, _ ) => panel.IsModal = true );
		AddSet( api, "SetPopupStayAtBack", ( panel, call ) => panel.StaysAtBack = call[2].IsTrue );
		AddSet( api, "SetDrawOnTop", ( panel, call ) => panel.IsOnTop = call[2].IsTrue );
		AddGet( api, "IsPopup", panel => panel.IsPopup );
		AddGet( api, "IsModal", panel => panel.IsModal );
		AddSet( api, "Prepare", ( panel, _ ) =>
		{
			panel.Prepare();
			PanelTree.Invalidate( panel );
		} );

		foreach ( var name in new[] { "SetAutoDelete", "SetRenderInScreenshots", "SetFocusTopLevel", "SetTabPosition", "SetDrawLanguageID", "SetDrawLanguageIDAtLeft", "AddText", "LoadControlsFromFile", "LoadControlsFromString", "SetPaintBorderEnabled" } )
		{
			AddSet( api, name, ( _, _ ) => { } );
		}
	}

	// adds where panels are and what moves them
	private static void AddPlaces( ClientLua lua )
	{
		var api = lua.Api;
		var tree = lua.Panels;
		api.Add( "Panel:GetPos", call => call.Return( Get( call ).X, Get( call ).Y ) );
		api.Add( "Panel:GetSize", call => call.Return( Get( call ).Width, Get( call ).Height ) );
		api.Add( "Panel:GetBounds", call => call.Return( [Get( call ).X, Get( call ).Y, Get( call ).Width, Get( call ).Height] ) );
		AddGet( api, "GetWide", panel => panel.Width );
		AddGet( api, "GetTall", panel => panel.Height );
		AddSet( api, "SetPos", ( panel, call ) => (panel.X, panel.Y) = (call.Integer( 2, 0 ), call.Integer( 3, 0 )) );
		AddSet( api, "SetSize", ( panel, call ) => tree.SetSize( panel, call.Integer( 2, 0 ), call.Integer( 3, 0 ) ) );
		AddSet( api, "SetWide", ( panel, call ) => tree.SetSize( panel, call.Integer( 2 ), panel.Height ) );
		AddSet( api, "SetTall", ( panel, call ) => tree.SetSize( panel, panel.Width, call.Integer( 2 ) ) );
		AddSet( api, "SetMinimumSize", ( panel, call ) =>
		{
			panel.LowestWidth = call.Integer( 2, 0 );
			panel.LowestHeight = call.Integer( 3, 0 );
			tree.SetSize( panel, panel.Width, panel.Height );
		} );

		AddGet( api, "GetDock", panel => (int)panel.Dock );
		AddSet( api, "Dock", ( panel, call ) =>
		{
			panel.Dock = (PanelDock)call.Integer( 2 );
			PanelTree.Invalidate( panel.Parent );
		} );
		AddSet( api, "DockMargin", ( panel, call ) =>
		{
			panel.Margin = ReadSides( call );
			PanelTree.Invalidate( panel.Parent );
		} );
		AddSet( api, "DockPadding", ( panel, call ) =>
		{
			panel.Padding = ReadSides( call );
			PanelTree.Invalidate( panel );
		} );
		api.Add( "Panel:GetDockMargin", call => ReturnSides( call, Get( call ).Margin ) );
		api.Add( "Panel:GetDockPadding", call => ReturnSides( call, Get( call ).Padding ) );

		AddSet( api, "InvalidateLayout", ( panel, call ) =>
		{
			PanelTree.Invalidate( panel );

			if ( call[2].IsTrue )
				tree.LayOut( panel );
		} );
		api.Add( "Panel:ChildrenSize", call =>
		{
			var (width, height) = GetChildrenSize( Get( call ) );
			return call.Return( width, height );
		} );
		AddSet( api, "SizeToChildren", ( panel, call ) =>
		{
			var (width, height) = GetChildrenSize( panel );
			tree.SetSize( panel, call[2].IsTrue ? width + panel.Padding.Right : panel.Width, call[3].IsTrue ? height + panel.Padding.Bottom : panel.Height );
		} );

		api.Add( "Panel:LocalToScreen", call =>
		{
			var (x, y) = Get( call ).GetOrigin();
			return call.Return( x + call.Number( 2, 0 ), y + call.Number( 3, 0 ) );
		} );
		api.Add( "Panel:ScreenToLocal", call =>
		{
			var (x, y) = Get( call ).GetOrigin();
			return call.Return( call.Number( 2, 0 ) - x, call.Number( 3, 0 ) - y );
		} );

		foreach ( var name in new[] { "CursorPos", "LocalCursorPos" } )
		{
			api.Add( $"Panel:{name}", call =>
			{
				var (x, y) = Get( call ).GetOrigin();
				return call.Return( Math.Floor( lua.Screen.Cursor.X - x ), Math.Floor( lua.Screen.Cursor.Y - y ) );
			} );
		}
	}

	// adds whether and how panels are drawn
	private static void AddLooks( ClientLua lua )
	{
		var api = lua.Api;
		var tree = lua.Panels;
		AddGet( api, "IsVisible", panel => panel.IsVisible );
		AddSet( api, "SetVisible", ( panel, call ) =>
		{
			if ( panel.IsVisible == call[2].IsTrue )
				return;

			panel.IsVisible = call[2].IsTrue;
			PanelTree.Invalidate( panel );
			PanelTree.Invalidate( panel.Dock == PanelDock.None ? null : panel.Parent );

			if ( !panel.IsVisible && tree.Focused is { } focused && (focused == panel || focused.IsInside( panel )) )
				tree.Focus( null );
		} );
		AddGet( api, "GetAlpha", panel => panel.Alpha );
		AddSet( api, "SetAlpha", ( panel, call ) => panel.Alpha = Math.Clamp( (float)call.Number( 2 ), 0, FULL ) );
		AddSet( api, "SetPaintedManually", ( panel, call ) => panel.IsPaintedManually = call[2].IsTrue );
		AddSet( api, "NoClipping", ( panel, call ) => panel.IsUnclipped = call[2].IsTrue );
		AddSet( api, "SetPaintBackgroundEnabled", ( panel, call ) => panel.HasBackground = call[2].IsTrue );
		AddSet( api, "SetCursor", ( panel, call ) => panel.Cursor = call.String( 2 ) );

		AddSet( api, "PaintManual", ( panel, _ ) => PaintFrom( lua, panel, panel.GetOrigin() ) );
		AddSet( api, "PaintAt", ( panel, call ) => PaintFrom( lua, panel, (call.Integer( 2 ), call.Integer( 3 )) ) );
		AddSet( api, "DrawFilledRect", ( panel, _ ) => CallSurface( lua, "DrawRect", panel ) );
		AddSet( api, "DrawOutlinedRect", ( panel, _ ) => CallSurface( lua, "DrawOutlinedRect", panel ) );
		AddSet( api, "DrawTexturedRect", ( panel, _ ) => CallSurface( lua, "DrawTexturedRect", panel ) );

		foreach ( var name in new[] { "SetFGColor", "SetFGColorEx" } )
		{
			AddSet( api, name, ( panel, call ) => panel.Colour = SurfaceApi.ReadColour( call, 2 ) );
		}

		foreach ( var name in new[] { "SetBGColor", "SetBGColorEx" } )
		{
			AddSet( api, name, ( panel, call ) => panel.Background = SurfaceApi.ReadColour( call, 2 ) );
		}

		AddGet( api, "GetFGColor", panel => GlobalApi.MakeColour( lua, (panel.Colour.Red, panel.Colour.Green, panel.Colour.Blue, panel.Colour.Alpha) ) );
		AddGet( api, "GetBGColor", panel => GlobalApi.MakeColour( lua, (panel.Background.Red, panel.Background.Green, panel.Background.Blue, panel.Background.Alpha) ) );

		// pictures the game makes itself, found under names no file can have
		AddSet( api, "SetPlayer", ( panel, call ) => panel.Image = lua.Materials.Find( $"avatar:{(call[2].Reference is LuaEntity { IsValid: true } player ? lua.Client.GetPlayer( player.Index )?.SteamId : null)}.png" ) );
		AddSet( api, "SetSteamID", ( panel, call ) => panel.Image = lua.Materials.Find( $"avatar:{call.String( 2 )}.png" ) );
		AddSet( api, "SetModel", ( panel, call ) => panel.Image = lua.Materials.Find( $"model:{call.String( 2 )}.png" ) );
		AddSet( api, "LoadTGAImage", ( panel, call ) => panel.Image = lua.Materials.Find( call.String( 2 ) ) );

		// these pictures are never out of date
		AddSet( api, "RebuildSpawnIcon", ( _, _ ) => { } );
		AddSet( api, "RebuildSpawnIconEx", ( _, _ ) => { } );
		AddSet( api, "SetSpawnIcon", ( panel, call ) => panel.Image = lua.Materials.Find( call.String( 2 ) ) );
	}

	// adds what text panels hold
	private static void AddText( ClientLua lua )
	{
		var api = lua.Api;
		var tree = lua.Panels;
		AddSet( api, "SetText", ( panel, call ) =>
		{
			var text = call.Runtime.ToText( call.Any( 2 ) );

			if ( panel.Editor is { } editor )
				editor.SetText( LuaText.FromBytes( text ) );
			else if ( panel.Rich is { } rich )
			{
				rich.Clear();
				rich.Append( text );
			}
			else
				panel.Text = text.Length > MAX_LABEL ? text[..MAX_LABEL] : text;
		} );

		foreach ( var name in new[] { "GetText", "GetValue" } )
		{
			AddGet( api, name, panel => panel.Editor is { } editor ? LuaText.ToBytes( editor.Text ) : panel.Rich?.Text ?? panel.Text );
		}

		AddSet( api, "SetFontInternal", ( panel, call ) => panel.Font = call.String( 2, panel.Font ) );
		AddGet( api, "GetFont", panel => panel.Font );
		AddSet( api, "SetContentAlignment", ( panel, call ) => panel.Alignment = Math.Clamp( call.Integer( 2 ), 1, 9 ) );
		AddGet( api, "GetContentAlignment", panel => panel.Alignment );
		AddSet( api, "SetTextInset", ( panel, call ) => (panel.InsetX, panel.InsetY) = (call.Integer( 2 ), call.Integer( 3 )) );
		api.Add( "Panel:GetTextInset", call => call.Return( Get( call ).InsetX, Get( call ).InsetY ) );
		AddSet( api, "SetWrap", ( panel, call ) => panel.IsWrapped = call[2].IsTrue );

		api.Add( "Panel:GetTextSize", call =>
		{
			var (width, height) = PanelText.GetSize( lua, Get( call ) );
			return call.Return( width, height );
		} );
		api.Add( "Panel:GetContentSize", call =>
		{
			var panel = Get( call );
			var (width, height) = PanelText.GetSize( lua, panel );
			return call.Return( width + panel.InsetX, height + panel.InsetY );
		} );

		AddSet( api, "SizeToContents", ( panel, _ ) =>
		{
			// others stay as they are unless their scripts know better
			if ( !panel.IsText && panel.Editor is null )
				return;

			var (width, height) = PanelText.GetSize( lua, panel );
			tree.SetSize( panel, width + panel.InsetX, height + panel.InsetY );
		} );

		AddSet( api, "DrawTextEntryText", ( panel, call ) =>
		{
			if ( panel.Editor is not null && call[2].Table is { } colour && call[3].Table is { } highlight && call[4].Table is { } caret )
				PanelText.PaintEntry( lua, panel, SurfaceApi.ReadColour( colour ), SurfaceApi.ReadColour( highlight ), SurfaceApi.ReadColour( caret ) );
		} );
		AddSet( api, "SetMultiline", ( panel, call ) => SetEditor( panel, editor => editor.IsMultiline = call[2].IsTrue ) );
		AddGet( api, "IsMultiline", panel => panel.Editor?.IsMultiline ?? false );
		AddSet( api, "SetMaximumCharCount", ( panel, call ) => SetEditor( panel, editor => editor.MaxLength = call.Integer( 2 ) ) );
		AddGet( api, "GetMaximumCharCount", panel => panel.Editor?.MaxLength ?? -1 );
		AddGet( api, "GetCaretPos", panel => panel.Editor?.Caret ?? 0 );
		AddSet( api, "SetCaretPos", ( panel, call ) => SetEditor( panel, editor => editor.Move( call.Integer( 2 ), false ) ) );
		AddSet( api, "SelectAll", ( panel, _ ) => SetEditor( panel, editor => editor.SelectAll() ) );
		AddSet( api, "SelectAllText", ( panel, _ ) => SetEditor( panel, editor => editor.SelectAll() ) );
		AddSet( api, "SelectNone", ( panel, _ ) => SetEditor( panel, editor => editor.Move( editor.Caret, false ) ) );
		AddSet( api, "SelectAllOnFocus", ( panel, _ ) => SetEditor( panel, editor => editor.SelectsOnFocus = true ) );
		AddSet( api, "SaveUndoState", ( panel, _ ) => SetEditor( panel, editor => editor.Save() ) );
		AddSet( api, "Undo", ( panel, _ ) => SetEditor( panel, editor => editor.Undo() ) );
		AddSet( api, "CopySelected", ( panel, _ ) => SetEditor( panel, editor => lua.Screen.Clipboard = editor.Selected ) );
		AddSet( api, "CutSelected", ( panel, _ ) => SetEditor( panel, editor =>
		{
			lua.Screen.Clipboard = editor.Selected;
			editor.Insert( "" );
		} ) );
		api.Add( "Panel:GetSelectedTextRange", call => call.Return( Get( call ).Editor?.Start ?? 0, Get( call ).Editor?.End ?? 0 ) );
		AddGet( api, "GetNumLines", panel => panel.Editor?.Lines.Length ?? panel.Rich?.Wrap( panel.Width, panel.Font, lua.Surface ).Count ?? 1 );
		AddGet( api, "GetLineHeight", panel => lua.Surface.Measure( "Wg", panel.Font ).Height );

		foreach ( var name in new[] { "SetAllowNonAsciiCharacters", "SetUnderlineFont", "SetVerticalScrollbarEnabled", "SetTextHidden", "SetTextSelectionColors", "Paste" } )
		{
			AddSet( api, name, ( _, _ ) => { } );
		}

		AddSet( api, "SetExpensiveShadow", ( panel, call ) => panel.Shadow = ((float)call.Number( 2, 0 ), SurfaceApi.ReadColour( call[3].Table )) );
		AddSet( api, "AppendText", ( panel, call ) => panel.Rich?.Append( call.String( 2 ) ) );
		AddSet( api, "AppendTextWithURLs", ( panel, call ) => panel.Rich?.Append( call.String( 2 ) ) );
		AddSet( api, "InsertColorChange", ( panel, call ) =>
		{
			if ( panel.Rich is { } rich )
				rich.Colour = SurfaceApi.ReadColour( call, 2 );
		} );
		AddSet( api, "InsertClickableTextStart", ( panel, call ) => SetRich( panel, rich => rich.Link = call.String( 2 ) ) );
		AddSet( api, "InsertClickableTextEnd", ( panel, _ ) => SetRich( panel, rich => rich.Link = null ) );
		AddSet( api, "InsertFade", ( panel, call ) => SetRich( panel, rich => rich.Fade( lua.Time + call.Number( 2 ), call.Number( 3 ) ) ) );
		AddSet( api, "ResetAllFades", ( panel, call ) => SetRich( panel, rich => rich.ResetFades( lua.Time, call[2].IsTrue, call[3].IsTrue, call.Number( 4, -1 ) ) ) );
		AddSet( api, "SetLineHeight", ( panel, call ) => SetRich( panel, rich => rich.LineHeight = (float)call.Number( 2 ) ) );
		AddSet( api, "SetToFullHeight", ( panel, _ ) => SetRich( panel, _ => tree.SetSize( panel, panel.Width, PanelText.GetFullHeight( lua, panel ) ) ) );
		AddSet( api, "GotoTextEnd", ( panel, _ ) => panel.Rich?.ScrollTo( 0 ) );
		AddSet( api, "GotoTextStart", ( panel, _ ) => panel.Rich?.ScrollTo( int.MaxValue ) );
	}

	// adds which panels get the mouse and keyboard
	private static void AddInput( ClientLua lua )
	{
		var api = lua.Api;
		var tree = lua.Panels;
		AddGet( api, "IsEnabled", panel => panel.IsEnabled );
		AddSet( api, "SetEnabled", ( panel, call ) => panel.IsEnabled = call[2].IsTrue );
		AddGet( api, "IsMouseInputEnabled", panel => panel.TakesMouse );
		AddSet( api, "SetMouseInputEnabled", ( panel, call ) => panel.TakesMouse = call[2].IsTrue );
		AddGet( api, "IsKeyboardInputEnabled", panel => panel.TakesKeyboard );

		foreach ( var name in new[] { "SetKeyboardInputEnabled", "SetKeyBoardInputEnabled" } )
		{
			AddSet( api, name, ( panel, call ) => panel.TakesKeyboard = call[2].IsTrue );
		}

		AddGet( api, "IsWorldClicker", panel => panel.IsWorldClicker );
		AddSet( api, "SetWorldClicker", ( panel, call ) => panel.IsWorldClicker = call[2].IsTrue );
		AddSet( api, "MouseCapture", ( panel, call ) => tree.Captured = call[2].IsTrue ? panel : tree.Captured == panel ? null : tree.Captured );
		AddGet( api, "HasFocus", panel => tree.Focused == panel );
		AddGet( api, "HasHierarchicalFocus", panel => tree.Focused is { } focused && (focused == panel || focused.IsInside( panel )) );
		AddSet( api, "RequestFocus", ( panel, _ ) => tree.Focus( panel ) );

		foreach ( var name in new[] { "KillFocus", "FocusNext", "FocusPrevious" } )
		{
			AddSet( api, name, ( panel, _ ) =>
			{
				if ( tree.Focused is { } focused && (focused == panel || focused.IsInside( panel )) )
					tree.Focus( null );
			} );
		}
	}

	private static void SetRich( LuaPanel panel, Action<RichText> change )
	{
		if ( panel.Rich is { } rich )
			change( rich );
	}

	private static void SetEditor( LuaPanel panel, Action<TextEditor> change )
	{
		if ( panel.Editor is { } editor )
			change( editor );
	}

	private static Sides ReadSides( LuaCall call )
	{
		return new Sides( call.Integer( 2, 0 ), call.Integer( 3, 0 ), call.Integer( 4, 0 ), call.Integer( 5, 0 ) );
	}

	private static int ReturnSides( LuaCall call, Sides sides )
	{
		return call.Return( [sides.Left, sides.Top, sides.Right, sides.Bottom] );
	}

	private static (float Width, float Height) GetChildrenSize( LuaPanel panel )
	{
		var children = panel.Children.Where( child => child.IsVisible && !child.IsRemoved ).ToList();
		return (children.Select( child => child.X + child.Width + child.Margin.Right ).DefaultIfEmpty().Max(), children.Select( child => child.Y + child.Height + child.Margin.Bottom ).DefaultIfEmpty().Max());
	}

	// draws a panel somewhere while something else is being drawn
	private static void PaintFrom( ClientLua lua, LuaPanel panel, (float X, float Y) origin )
	{
		if ( lua.Surface.Canvas is null )
			return;

		var (outer, area) = (lua.Surface.Origin, lua.Surface.Area);
		lua.Panels.PaintTree( panel, origin, new ScreenRect( 0, 0, lua.Screen.Width, lua.Screen.Height ), 1 );
		lua.Surface.Move( outer, area );
	}

	private static void CallSurface( ClientLua lua, string name, LuaPanel panel )
	{
		lua.CallLibrary( "surface", name, 0, 0, panel.Width, panel.Height );
	}
}
