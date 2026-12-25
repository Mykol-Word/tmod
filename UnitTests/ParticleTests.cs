using System.IO;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vector = System.Numerics.Vector3;

[TestClass]
public class ParticleTests
{
	private const float TICK = 0.05f;

	// a world with a floor at height 0
	private sealed class Floor : IParticleWorld
	{
		public List<string> Missing { get; } = new();

		public (Vector Position, Vector Normal)? Trace( Vector start, Vector end )
		{
			return start.Z >= 0 && end.Z < 0 ? (Vector.Lerp( start, end, start.Z / (start.Z - end.Z) ), Vector.UnitZ) : null;
		}

		public Vector GetLight( Vector point )
		{
			return Vector.One;
		}

		public void ReportMissing( string function )
		{
			Missing.Add( function );
		}
	}

	[TestMethod]
	public void FilesAreReadWithTheirChildren()
	{
		var systems = PcfFile.Read( MakeFile() );
		Assert.AreEqual( 2, systems.Count );
		Assert.AreEqual( "smoke", systems[0].Name );
		Assert.AreEqual( "particle/smoke", systems[0].Material );
		Assert.AreEqual( ("spark", 0.5f), systems[0].Children.Select( child => (child.Definition.Name, child.Delay) ).Single() );
		Assert.AreEqual( new Vector( 0, 0, 1 ), systems[0].Values.GetVector( "normal" ) );
		Assert.AreEqual( 64f / 255, systems[0].Values.GetColour( "color" ).Alpha, 0.001f );
		Assert.ThrowsException<InvalidDataException>( () => PcfFile.Read( MakeFile()[..200] ) );
		Assert.ThrowsException<InvalidDataException>( () => PcfFile.Read( new byte[50] ) );
	}

	[TestMethod]
	public void ParticlesFallGrowFadeAndEnd()
	{
		var system = Make( out _,
			("emitters", Function( "emit_instantaneously", ("num_to_emit", 10) )),
			("initializers", Function( "Lifetime Random", ("lifetime_min", 1f), ("lifetime_max", 1f) )),
			("initializers", Function( "Radius Random", ("radius_min", 4f), ("radius_max", 4f) )),
			("operators", Function( "Movement Basic", ("gravity", new Vector( 0, 0, -100 )) )),
			("operators", Function( "Radius Scale", ("radius_end_scale", 3f) )),
			("operators", Function( "Alpha Fade Out Random", ("fade out time min", 0.5f), ("fade out time max", 0.5f) )),
			("operators", Function( "Lifespan Decay" )) );
		Assert.IsFalse( system.IsOver );
		Run( system, 0.5f );
		Assert.AreEqual( 10, system.Particles.Count );
		Assert.AreEqual( -12.5f, system.Particles[0].Position.Z, 2 );
		Assert.AreEqual( 8, system.Particles[0].Radius, 0.5f );
		Assert.AreEqual( 1, system.Particles[0].Alpha, 0.1f );
		Run( system, 0.4f );
		Assert.IsTrue( system.Particles[0].Alpha < 0.3f );
		Run( system, 0.3f );
		Assert.IsTrue( system.IsOver );
	}

	[TestMethod]
	public void EmittersKeepTheirRateUntilStopped()
	{
		var system = Make( out _, ("emitters", Function( "emit_continuously", ("emission_rate", 20f) )) );
		Run( system, 1 );
		Assert.AreEqual( 20, system.Particles.Count, 1 );
		system.Stop( false );
		Run( system, 1 );
		Assert.AreEqual( 20, system.Particles.Count, 1 );
		system.Stop( true );
		Assert.IsTrue( system.IsOver );
	}

	[TestMethod]
	public void ParticlesFollowPointsAndBounce()
	{
		var system = Make( out _, ("emitters", Function( "emit_instantaneously", ("num_to_emit", 1) )), ("operators", Function( "Movement Lock to Control Point" )) );
		Run( system, 0.1f );
		system.SetPoint( 0, new ParticlePoint { Position = new Vector( 50, 0, 0 ) } );
		Run( system, 0.2f );
		Assert.AreEqual( new Vector( 50, 0, 0 ), system.Particles[0].Position );

		var falling = Make( out _,
			("emitters", Function( "emit_instantaneously", ("num_to_emit", 1) )),
			("initializers", Function( "Position Modify Offset Random", ("offset min", new Vector( 0, 0, 10 )), ("offset max", new Vector( 0, 0, 10 )) )),
			("operators", Function( "Movement Basic", ("gravity", new Vector( 0, 0, -400 )) )),
			("constraints", Function( "Collision via traces", ("amount of bounce", 1f), ("radius scale", 0f) )) );
		Run( falling, 3 );
		Assert.IsTrue( falling.Particles[0].Position.Z >= 0 );
	}

	[TestMethod]
	public void UnknownFunctionsAreReported()
	{
		_ = Make( out var world, ("operators", Function( "made up" )), ("emitters", Function( "emit everything" )) );
		CollectionAssert.AreEquivalent( new[] { "made up", "emit everything" }, world.Missing );
	}

	[TestMethod]
	public void SheetsGiveFramesInTurn()
	{
		var sheet = new SpriteSheet( MakeSheet() );
		Assert.AreEqual( 2, sheet.GetLength( 0 ) );
		var (now, next, blend) = sheet.Get( 0, 0.25f );
		Assert.AreEqual( (0f, 0.5f, 0.5f), (now.Left, next.Left, blend) );
		Assert.AreEqual( 0.5f, sheet.Get( 0, 1.75f ).Now.Left );
	}

	private static byte[] MakeSheet()
	{
		var writer = new BinaryWriter( new MemoryStream() );

		foreach ( var number in new[] { 0, 1, 0, 0, 2 } )
		{
			writer.Write( number );
		}

		writer.Write( 2f );

		foreach ( var number in new[] { 1f, 0, 0, 0.5f, 1, 1, 0.5f, 0, 1, 1 } )
		{
			writer.Write( number );
		}

		return ((MemoryStream)writer.BaseStream).ToArray();
	}

	private static void Run( ParticleSimulation system, float seconds )
	{
		for ( var time = 0f; time < seconds - TICK / 2; time += TICK )
		{
			system.Update( TICK );
		}
	}

	private static DmxElement Function( string name, params (string Name, object Value)[] values )
	{
		var function = new DmxElement();
		function.Values["functionName"] = name;

		foreach ( var (key, value) in values )
		{
			function.Values[key] = value;
		}

		return function;
	}

	private static ParticleSimulation Make( out Floor world, params (string List, DmxElement Function)[] functions )
	{
		var values = new DmxElement();

		foreach ( var group in functions.GroupBy( pair => pair.List ) )
		{
			values.Values[group.Key] = group.Select( pair => (object)pair.Function ).ToList();
		}

		return new ParticleSimulation( new ParticleDefinition { Values = values }, world = new Floor() );
	}

	// returns a file with a system of smoke that has one of sparks as its child
	private static byte[] MakeFile()
	{
		var words = new List<string> { "DmeParticleSystemDefinition", "DmeParticleChild", "material", "normal", "color", "children", "child", "delay" };
		var writer = new BinaryWriter( new MemoryStream() );

		void Text( string text )
		{
			writer.Write( Encoding.UTF8.GetBytes( text + "\0" ) );
		}

		void Value( string name, byte type )
		{
			writer.Write( (ushort)words.IndexOf( name ) );
			writer.Write( type );
		}

		void Head( string type, string name )
		{
			writer.Write( (ushort)words.IndexOf( type ) );
			Text( name );
			writer.Write( new byte[16] );
		}

		Text( "<!-- dmx encoding binary 2 format pcf 1 -->\n" );
		writer.Write( (ushort)words.Count );
		words.ForEach( Text );
		writer.Write( 3 );
		Head( words[0], "smoke" );
		Head( words[1], "link" );
		Head( words[0], "spark" );

		writer.Write( 4 );
		Value( "material", 5 );
		Text( "particle/smoke" );
		Value( "normal", 10 );
		writer.Write( 0f );
		writer.Write( 0f );
		writer.Write( 1f );
		Value( "color", 8 );
		writer.Write( new byte[] { 255, 255, 255, 64 } );
		Value( "children", 15 );
		writer.Write( 1 );
		writer.Write( 1 );

		writer.Write( 2 );
		Value( "child", 1 );
		writer.Write( 2 );
		Value( "delay", 3 );
		writer.Write( 0.5f );

		writer.Write( 0 );
		return ((MemoryStream)writer.BaseStream).ToArray();
	}
}
