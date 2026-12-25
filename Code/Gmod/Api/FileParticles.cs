using System;
using Vector = System.Numerics.Vector3;

// a particle system of a file while it runs
public sealed class FileParticles : IGameParticles, IParticleWorld
{
	private const uint MASK_WORLD = 0x1400B;
	private const int SKY = 6;

	private readonly ClientLua lua;
	private readonly ParticleSimulation simulation;
	private readonly List<ParticleRenderer> renderers = new();
	private Paint colour = new( 255, 255, 255 );

	public bool IsRunning => !simulation.IsOver;
	public bool IsHidden { get; set; }
	public bool IsPaused { get; set; }

	public FileParticles( ClientLua lua, ParticleDefinition definition )
	{
		this.lua = lua;
		simulation = new ParticleSimulation( definition, this );
		AddRenderers( simulation );
	}

	private void AddRenderers( ParticleSimulation system )
	{
		var material = lua.Materials.Find( system.Definition.Material );
		var sheet = lua.Materials.FindSheet( material.IsLens ? lua.Materials.FindBump( material ) : material.Texture );
		system.GetSequenceLength = number => sheet?.GetLength( number ) ?? 1;

		foreach ( var values in system.Definition.Renderers )
		{
			if ( ParticleRenderer.IsKnown( values ) && !material.IsMissing )
				renderers.Add( new ParticleRenderer( system, values, material, sheet ) );
			else if ( !material.IsMissing )
				ReportMissing( values.GetText( "functionName" ) );
		}

		foreach ( var child in system.Children )
		{
			AddRenderers( child );
		}
	}

	public void Place( Vector position, Vector angles, float scale )
	{
		SetPoint( 0, position, angles );
	}

	public void SetPoint( int number, Vector position, Vector angles, (Vector Mins, Vector Maxs) bounds = default )
	{
		if ( float.IsFinite( position.LengthSquared() ) && float.IsFinite( angles.LengthSquared() ) )
			simulation.SetPoint( number, new ParticlePoint { Position = position, Angles = angles, Mins = bounds.Mins, Maxs = bounds.Maxs } );
	}

	public void Paint( Paint colour )
	{
		this.colour = colour;
	}

	public void Stop( bool at_once )
	{
		simulation.Stop( at_once );
	}

	public void Update( float seconds )
	{
		if ( !IsPaused )
			simulation.Update( seconds );
	}

	public void Draw()
	{
		if ( IsHidden )
			return;

		foreach ( var renderer in renderers )
		{
			renderer.Draw( lua.Stage, colour );
		}
	}

	public (Vector Position, Vector Normal)? Trace( Vector start, Vector end )
	{
		return lua.World.Trace( new TraceQuery( start, end, Vector.Zero, Vector.Zero, MASK_WORLD, false, null ) ) is { IsHit: true } hit && (hit.SurfaceFlags & SKY) == 0 ? (Vector.Lerp( start, end, hit.Fraction ), hit.Normal) : null;
	}

	public Vector GetLight( Vector point )
	{
		return lua.World.GetLight( point );
	}

	public void ReportMissing( string function )
	{
		lua.Api.ReportMissing( $"particle function {function}" );
	}
}
