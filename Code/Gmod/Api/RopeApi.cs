using System;
using Vector = System.Numerics.Vector3;

// ropes that only this client has, which hang between two entities
public sealed class RopeApi
{
	private const string CLASS = "class C_RopeKeyframe";
	private const string USUAL = "cable/cable";
	private const int LEAST_PARTS = 2;
	private const int MOST_PARTS = 10;
	private const float TEXTURE_LENGTH = 16;

	// one end of a rope: a place on an entity, or one of its attachments
	private sealed record End( LuaEntity Entity, Vector Offset, int Attachment );

	private sealed record Rope( LuaEntity Entity, End From, End To, LuaMaterial Material, float Slack, float Width, int Parts, bool Hangs );

	private readonly ClientLua lua;
	private readonly List<Rope> ropes = new();
	private readonly List<StageCorner> corners = new();

	public RopeApi( ClientLua lua )
	{
		this.lua = lua;
		lua.Api.Add( "ents.CreateClientRope", call =>
		{
			var extra = call[5].Table;

			float Read( string name, float usual )
			{
				return extra is not null && extra[name].TryNumber( out var number ) ? (float)number : usual;
			}

			var material = lua.Materials.Find( extra?["material"].String?.Text ?? USUAL );
			var parts = Math.Clamp( (int)Read( "segments", 8 ), LEAST_PARTS, MOST_PARTS );
			var hangs = extra is null || !extra["nogravity"].IsTrue || extra["nogravity"] is { IsNumber: true, Number: 0 };
			var rope = new Rope( lua.Entities.Create( CLASS ), ReadEnd( call, 1 ), ReadEnd( call, 3 ), material, Read( "slack", 0 ), Read( "width", 2 ), parts, hangs );
			ropes.Add( rope );
			return call.Return( rope.Entity );
		} );
	}

	private static End ReadEnd( LuaCall call, int index )
	{
		return call[index + 1].Reference is LuaVector offset ? new End( call.Entity( index ), offset.Value, 0 ) : new End( call.Entity( index ), Vector.Zero, call.Integer( index + 1, 0 ) );
	}

	// draws every rope, and takes away those that lost an end
	public void Draw()
	{
		foreach ( var rope in ropes.Where( rope => !rope.From.Entity.IsValid || !rope.To.Entity.IsValid ) )
		{
			lua.Entities.Remove( rope.Entity );
		}

		ropes.RemoveAll( rope => !rope.Entity.IsValid );

		foreach ( var rope in ropes )
		{
			Draw( rope );
		}
	}

	private void Draw( Rope rope )
	{
		var (from, to) = (FindPlace( rope.From ), FindPlace( rope.To ));
		var distance = Vector.Distance( from, to );
		var sag = rope.Hangs ? SourceMath.GetSag( distance + MathF.Max( 0, rope.Slack ), distance ) : 0;
		corners.Clear();

		for ( var i = 0; i <= rope.Parts; i++ )
		{
			var share = (float)i / rope.Parts;
			var place = Vector.Lerp( from, to, share ) - Vector.UnitZ * sag * 4 * share * (1 - share);
			corners.Add( new StageCorner( place, rope.Width, distance * share / TEXTURE_LENGTH, new Paint( 255, 255, 255 ) ) );
		}

		lua.Stage.DrawBeam( rope.Material, corners );
	}

	private Vector FindPlace( End end )
	{
		if ( end.Attachment > 0 )
			return lua.GetAttachmentPlace( end.Entity, end.Attachment ).Position;

		var (position, angles) = lua.GetPlace( end.Entity );
		var (forward, left, up) = SourceMath.GetAxes( angles );
		return position + forward * end.Offset.X + left * end.Offset.Y + up * end.Offset.Z;
	}
}
