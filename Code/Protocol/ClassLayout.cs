using System;
using System.Globalization;
using System.IO;
using System.Numerics;

// every networked entity class of one gmod build
public sealed class ClassLayout
{
	private readonly Dictionary<string, List<EntityProperty>> tables = new();
	private readonly List<EntityClass> classes = new();

	public IReadOnlyList<EntityClass> Classes => classes;
	public int IdBits => BitOperations.Log2( (uint)classes.Count ) + 1;

	// reads the text written by Tools/class_tables.py
	public static ClassLayout Parse( string text )
	{
		var layout = new ClassLayout();
		var roots = new List<string[]>();
		List<EntityProperty> table = null;

		foreach ( var line in text.Split( '\n' ) )
		{
			var parts = line.TrimEnd( '\r' ).Split( '\t' );

			if ( parts[0] == "class" && parts.Length == 4 )
				roots.Add( parts );
			else if ( parts[0] == "table" && parts.Length == 2 )
				layout.tables[parts[1]] = table = new List<EntityProperty>();
			else if ( parts.Length > 1 )
				table.Add( ReadProperty( parts, table.LastOrDefault() ) );
		}

		foreach ( var root in roots )
		{
			layout.classes.Add( layout.BuildClass( int.Parse( root[1] ), root[2], root[3] ) );
		}

		return layout;
	}

	// returns the property on one line, whose elements are described by the line before if it is an array
	private static EntityProperty ReadProperty( string[] parts, EntityProperty previous )
	{
		var type = (PropertyType)int.Parse( parts[1] );

		return new EntityProperty
		{
			Name = parts[0],
			Type = type,
			Bits = int.Parse( parts[2] ),
			Low = float.Parse( parts[3], CultureInfo.InvariantCulture ),
			High = float.Parse( parts[4], CultureInfo.InvariantCulture ),
			Elements = int.Parse( parts[5] ),
			Flags = (PropertyFlags)int.Parse( parts[6] ),
			TableName = parts[7],
			Element = type == PropertyType.Array ? previous : null
		};
	}

	// returns a class with its nested tables laid out as one numbered list
	private EntityClass BuildClass( int id, string name, string root )
	{
		var excluded = new HashSet<(string, string)>();
		FindExcluded( root, excluded );

		var properties = new List<(string Name, EntityProperty Property)>();
		AddTable( root, "", excluded, properties );
		MoveFrequentFirst( properties );
		return new EntityClass( id, name, properties );
	}

	// collects every property a table or its children leave out of another
	private void FindExcluded( string table, HashSet<(string, string)> excluded )
	{
		foreach ( var property in tables[table] )
		{
			if ( property.Has( PropertyFlags.Exclude ) )
				excluded.Add( (property.TableName, property.Name) );
			else if ( property.Type == PropertyType.Table )
				FindExcluded( property.TableName, excluded );
		}
	}

	// adds a table's properties, after those of the tables inside it
	private void AddTable( string table, string prefix, HashSet<(string, string)> excluded, List<(string, EntityProperty)> properties )
	{
		var own = new List<(string, EntityProperty)>();
		CollectTable( table, prefix, excluded, properties, own );
		properties.AddRange( own );
	}

	// sorts a table's properties into its own and those of tables inside it
	private void CollectTable( string table, string prefix, HashSet<(string, string)> excluded, List<(string, EntityProperty)> properties, List<(string, EntityProperty)> own )
	{
		foreach ( var property in tables[table] )
		{
			if ( property.Has( PropertyFlags.Exclude | PropertyFlags.InsideArray ) || excluded.Contains( (table, property.Name) ) )
				continue;

			if ( property.Type != PropertyType.Table )
				own.Add( (prefix + property.Name, property) );
			else if ( property.Has( PropertyFlags.Collapsible ) )
				CollectTable( property.TableName, prefix, excluded, properties, own );
			else
				AddTable( property.TableName, GetPrefix( property ), excluded, properties );
		}
	}

	// returns what to put before names inside a table, needed when it only numbers its entries
	private string GetPrefix( EntityProperty property )
	{
		return tables[property.TableName].Any( entry => entry.Name == "000" ) ? $"{property.Name}." : "";
	}

	// swaps the properties that change often to the front, exactly as the server does
	private static void MoveFrequentFirst( List<(string Name, EntityProperty Property)> properties )
	{
		var start = 0;

		for ( var i = 0; i < properties.Count; i++ )
		{
			if ( !properties[i].Property.Has( PropertyFlags.ChangesOften ) )
				continue;

			(properties[start], properties[i]) = (properties[i], properties[start]);
			start++;
		}
	}
}
