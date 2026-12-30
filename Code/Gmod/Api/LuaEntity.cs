using Vector = System.Numerics.Vector3;

// something in the world as lua holds it, which is NULL once it is gone
public sealed class LuaEntity : LuaUserdata
{
	// the number of things only this client has
	public const int CLIENT_ONLY = -1;

	// a change to something the server also says, with what it said then and the command that led to it
	private readonly record struct Change( PropertyValue Before, int Command );

	private readonly Dictionary<string, double> numbers = new();
	private readonly Dictionary<string, LuaValue> variables = new();
	private readonly Dictionary<string, Change> changes = new();

	// what the server says about it, or null for things only this client has and NULL
	public Entity Source { get; init; }
	public int Index { get; init; }
	public string ClassName { get; init; } = "";
	public bool IsValid { get; set; }

	// what lua keeps on it
	public LuaTable Table { get; set; } = new();

	// what lua changed on this side only, over what the server says
	public Vector? Position { get; set; }
	public Vector? Angles { get; set; }
	public string Model { get; set; }
	public string Material { get; set; }
	public bool IsHidden { get; set; }
	public LuaEntity Parent { get; set; }
	public IReadOnlyDictionary<string, double> Numbers => numbers;
	public IReadOnlyDictionary<string, LuaValue> Variables => variables;
	public Dictionary<string, LuaValue> Proxies { get; } = new();

	// the networked values scripts were last told of, and what the server's entity was at then
	public int SeenVersion { get; set; } = -1;
	public IReadOnlyDictionary<int, GmodValue> SeenValues { get; set; }
	public Dictionary<int, string> SubMaterials { get; } = new();
	public Dictionary<int, int> BodyGroups { get; } = new();
	public uint? Colour { get; set; }

	// how lua poses its bones on top of its animation, by their numbers
	public Dictionary<int, BoneShift> BoneShifts { get; } = new();
	public Dictionary<int, int> BoneJiggles { get; } = new();

	// where lua put bones itself for this frame
	public Dictionary<int, (Vector Position, Vector Angles, Vector Scale)> BonePlaces { get; } = new();

	// what its model is moved, turned and stretched by when drawn, or null
	public LuaMatrix RenderMatrix { get; set; }

	// what cuts a part of the model off while that is on
	public StageCut? Cut { get; set; }
	public bool IsCut { get; set; }

	// what lua wants called when something happens to it, by what happens and then the number of the function
	public Dictionary<string, SortedList<int, LuaValue>> Callbacks { get; } = new();

	// its solid body, or null as for everything of the server's
	public LuaPhysics Physics { get; set; }

	// how large lua says it is, or null to go by what it is
	public (Vector Mins, Vector Maxs)? Bounds { get; set; }
	public (Vector Mins, Vector Maxs)? RenderBounds { get; set; }
	public bool HasShadow { get; set; } = true;

	// when its script wants to think again
	public double NextThink { get; set; }

	// who had it and what class of player it was when its scripts were last told
	public double ToldOwner { get; set; }
	public double ToldClass { get; set; }

	private string kind;

	// the box around it, and what the server said and where it was when that was found
	public (int Version, Vector Position, Vector Angles, Vector Mins, Vector Maxs)? KnownBox { get; set; }

	// true if lua changed anything about how or where it is seen
	public bool IsChanged => IsHidden || IsCut || !HasShadow || numbers.Count > 0 || Position is not null || Angles is not null || Model is not null || Material is not null || Parent is not null || Colour is not null || RenderMatrix is not null
		|| SubMaterials.Count > 0 || BodyGroups.Count > 0 || BoneShifts.Count > 0 || BoneJiggles.Count > 0 || BonePlaces.Count > 0 || Callbacks.Count > 0;

	// how often lua started an animation of it over
	public int Restarts { get; set; }

	// changes a number on this side, during one of the player's commands or 0
	public void Set( string property, double value, int command = 0 )
	{
		numbers[property] = value;
		Watch( property, command );
	}

	public void Set( string property, LuaValue value, int command = 0 )
	{
		variables[property] = value;
		Watch( property, command );
	}

	// goes back to what the server says about a property
	public void Forget( string property )
	{
		numbers.Remove( property );
		variables.Remove( property );
		changes.Remove( property );
	}

	// drops the changes the server has had its say about since, given the last command it has run
	public void Settle( int processed_command )
	{
		if ( changes.Count == 0 )
			return;

		foreach ( var (property, change) in changes.ToList() )
		{
			if ( change.Command > 0 ? processed_command <= change.Command : Source.Get( property ).Equals( change.Before ) )
				continue;

			changes.Remove( property );
			numbers.Remove( property );
			variables.Remove( property );
		}
	}

	private void Watch( string property, int command )
	{
		if ( Source is not null && Source.Class.FindSlot( property ) >= 0 )
			changes[property] = new Change( Source.Get( property ), command );
	}

	public override string Kind => kind ??= Meta?["MetaName"].String?.Text ?? "Entity";
}
