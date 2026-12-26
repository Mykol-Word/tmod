using System;
using System.IO;

// a setting a gamemode lets whoever starts a server choose; choices are pairs of a value and its name
public sealed record GamemodeSetting( string Name, string Text, string Help, string Type, string Default, List<(string Value, string Text)> Choices )
{
	public bool IsSwitch => Type.Equals( "CheckBox", StringComparison.OrdinalIgnoreCase );
}

// what a gamemode says about itself in the text file in its folder
public sealed class GamemodeFile
{
	public string Name { get; }
	public string Title { get; }
	public string Base { get; }

	// true if gmod's menu offers it
	public bool IsListed { get; }

	// patterns for the names of the maps made for it
	public string[] Maps { get; }
	public List<GamemodeSetting> Settings { get; } = new();

	// reads the file, throwing if it is malformed
	public GamemodeFile( string name, string text )
	{
		var about = KeyValues.Parse( text ).Children.FirstOrDefault() ?? throw new InvalidDataException( $"the file of the gamemode {name} is empty" );
		Name = name;
		Title = about.Get( "title", name );
		Base = about.Get( "base" );
		IsListed = about.Get( "menusystem" ) == "1";
		Maps = about.Get( "maps" ).Split( '|', StringSplitOptions.RemoveEmptyEntries );

		foreach ( var setting in about.Find( "settings" )?.Children ?? [] )
		{
			if ( setting.Get( "name" ) is not { Length: > 0 } called )
				continue;

			var choices = setting.Find( "choices" )?.Children.Select( choice => (choice.Get( "value" ), choice.Get( "text" )) ).ToList() ?? new();
			Settings.Add( new GamemodeSetting( called, setting.Get( "text", called ), setting.Get( "help" ), setting.Get( "type" ), setting.Get( "default" ), choices ) );
		}
	}
}
