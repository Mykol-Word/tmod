using System;
using System.Numerics;
using Vector = System.Numerics.Vector3;

// the sky as gmod's lua draws on it, which is so far away that everything in the world is in front
public sealed class SkyStage : IStage
{
	private const float REACH = 20000;
	private const float NEAREST = 1;

	private readonly IStage world;
	private readonly ClientLua lua;

	public SkyStage( IStage world, ClientLua lua )
	{
		this.world = world;
		this.lua = lua;
	}

	public ICanvas AddPlane( Vector position, Vector angles, float scale )
	{
		var share = GetShare( position );
		return world.AddPlane( Move( position, share ), angles, scale * share );
	}

	public void DrawTriangles( LuaMaterial material, ReadOnlySpan<StageCorner> corners, bool ignores_depth )
	{
		var moved = corners.ToArray();
		var share = moved.Select( corner => GetShare( corner.Position ) ).DefaultIfEmpty().Min();
		world.DrawTriangles( material, Array.ConvertAll( moved, corner => corner with { Position = Move( corner.Position, share ) } ), false );
	}

	public bool DrawMesh( LuaMaterial material, LuaMesh mesh, in Matrix4x4 transform, bool ignores_depth )
	{
		return false;
	}

	public void DrawModel( in StageModel model )
	{
		var share = GetShare( model.Position );
		world.DrawModel( model with { Position = Move( model.Position, share ), Scale = model.Scale * share } );
	}

	public void HideModel( LuaEntity entity )
	{
		world.HideModel( entity );
	}

	public void OutlineModel( LuaEntity entity, Paint colour, float width, bool ignores_depth )
	{
		world.OutlineModel( entity, colour, width, ignores_depth );
	}

	public void AddLight( in StageLight light )
	{
		world.AddLight( light );
	}

	// returns how much larger something has to be to look the same from far away
	private float GetShare( Vector position )
	{
		return REACH / MathF.Max( Vector.Distance( position, lua.Stage.Camera.Position ), NEAREST );
	}

	// returns where something seen by the camera of the moment is seen the same way by the player
	private Vector Move( Vector position, float share )
	{
		var camera = lua.Stage.Camera;
		var eyes = lua.World.Eyes;
		var way = (position - camera.Position) * share;

		if ( camera.Angles != eyes.Angles )
		{
			var (from, to) = (SourceMath.GetAxes( camera.Angles ), SourceMath.GetAxes( eyes.Angles ));
			way = to.Forward * Vector.Dot( way, from.Forward ) + to.Left * Vector.Dot( way, from.Left ) + to.Up * Vector.Dot( way, from.Up );
		}

		return eyes.Position + way;
	}
}
