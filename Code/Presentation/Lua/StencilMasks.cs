using System;
using System.Numerics;
using Sandbox.UI;

// shows drawing only where stencils let it, by keeping for every number a picture of where it is
public sealed class StencilMasks
{
	private const int STEP = 32;
	private const int MAX_MASKS = 512;

	private readonly Rect everything;
	private readonly List<Texture> free = new();
	private readonly List<Texture> used = new();

	// where each number is, as white on black, or null if it is everywhere
	private readonly Dictionary<int, Texture> regions = new();

	// the part of the drawing that stencils matter to, which is not known before they are used
	private Rect? area;

	// makes masks for drawing in an area
	public StencilMasks( Rect everything )
	{
		this.everything = everything;
	}

	// lets go of the last frame's masks, keeping those that were needed for the next one
	public void Reset()
	{
		foreach ( var texture in free )
		{
			texture.Dispose();
		}

		free.Clear();
		free.AddRange( used );
		used.Clear();
	}

	public void Delete()
	{
		Reset();
		Reset();
	}

	// returns steps that look as others do with their stencils, without having any
	public List<PaintStep> Apply( List<PaintStep> steps )
	{
		if ( !steps.Any( step => step.Shape == PaintShape.Stencil && step.Stencil is not null ) )
			return steps;

		var result = new List<PaintStep>();
		var group = new List<PaintStep>();
		var (clip, transform) = (PaintStep.UNLIMITED, Matrix3x2.Identity);
		Stencil? stencil = null;
		Clear( 0 );

		void Finish( int next )
		{
			if ( stencil is { } known && group.Any( step => step.IsDrawing || step.Shape == PaintShape.Filter ) )
				Draw( result, group, known, area ??= FindArea( steps, next - group.Count( step => step.IsDrawing ), clip, transform, group ) );

			group.Clear();
			group.Add( PaintStep.Clip( clip ) );
			group.Add( PaintStep.Move( new Matrix4x4( transform ) ) );
		}

		for ( var i = 0; i < steps.Count; i++ )
		{
			var step = steps[i];

			switch ( step.Shape )
			{
				case PaintShape.Stencil:
					Finish( i );
					stencil = step.Stencil;
					result.AddRange( group );
					continue;
				case PaintShape.Mark:
					Finish( i );
					Clear( step.Number );
					continue;
				case PaintShape.Clear:
					Finish( i );
					result.Add( step );
					continue;
				case PaintShape.Clip:
					clip = step.Area;
					break;
				case PaintShape.Transform:
					transform = step.Transform;
					break;
			}

			(stencil is null ? result : group).Add( step );

			if ( step.IsDrawing && stencil is { DependsOnTurns: true } )
				Finish( i + 1 );
		}

		Finish( steps.Count );
		return result;
	}

	// gives every pixel the same number
	private void Clear( int number )
	{
		regions.Clear();
		regions[number] = null;
		area = null;
	}

	// returns everything stencils are used on from a group until they are cleared next
	private Rect FindArea( List<PaintStep> steps, int next, Rect clip, Matrix3x2 transform, List<PaintStep> group )
	{
		var low = new Vector2( float.MaxValue );
		var high = new Vector2( float.MinValue );
		var is_used = true;

		foreach ( var step in group.Concat( steps.Skip( next ) ) )
		{
			if ( step.Shape == PaintShape.Mark )
				break;

			if ( step.Shape == PaintShape.Clip )
				clip = step.Area;
			else if ( step.Shape == PaintShape.Transform )
				transform = step.Transform;
			else if ( step.Shape == PaintShape.Stencil )
				is_used = step.Stencil is not null;

			if ( !is_used || !step.IsDrawing )
				continue;

			// clips are not moved by what moves drawing
			var bounds = PaintList.Limit( step.GetBounds( transform ), clip, everything );

			if ( bounds.Width <= 0 || bounds.Height <= 0 )
				continue;

			low = Vector2.Min( low, bounds.TopLeft );
			high = Vector2.Max( high, bounds.BottomRight );
		}

		if ( high.x <= low.x )
			return new Rect( 0, 0, STEP, STEP );

		low = new Vector2( MathF.Floor( low.x ), MathF.Floor( low.y ) );
		var size = high - low;
		return new Rect( low, new Vector2( MathF.Ceiling( size.x / STEP ), MathF.Ceiling( size.y / STEP ) ) * STEP );
	}

	// adds what is seen of a group, and changes the numbers under it
	private void Draw( List<PaintStep> result, List<PaintStep> group, Stencil stencil, Rect area )
	{
		var shown = regions.Where( region => stencil.Shows( region.Key ) ).Select( region => region.Value ).ToList();

		if ( shown.Count == regions.Count )
		{
			result.AddRange( group );
		}
		else if ( shown.Count > 0 && used.Count < MAX_MASKS )
		{
			// what is behind a group cannot be reached from within it
			result.AddRange( group.Select( step => step.Shape == PaintShape.Filter ? step with { Area = PaintList.Limit( step.Area, area, everything ) } : step ).Where( step => step.Shape is PaintShape.Filter or PaintShape.Clip or PaintShape.Transform ) );

			if ( group.Any( step => step.IsDrawing ) )
				result.Add( new PaintStep( PaintShape.Group ) { Steps = group.Where( step => step.Shape != PaintShape.Filter ).ToList(), Area = area, Texture = shown.Count == 1 ? shown[0] : Merge( shown, area.Size ) } );
		}

		Change( group, stencil, area );
	}

	// returns a mask of everything that is in one of several
	private Texture Merge( List<Texture> masks, Vector2 size )
	{
		var result = Take( size );
		using var painter = Painter.Begin( result );
		painter.Clear( Color.Black );
		painter.BlendMode = BlendMode.Lighten;

		foreach ( var mask in masks )
		{
			painter.Texture( mask, new Rect( 0, size ), Color.White );
		}

		return result;
	}

	// moves what a group covers from where its numbers were to where they are now
	private void Change( List<PaintStep> group, Stencil stencil, Rect area )
	{
		var changed = regions.Keys.Where( number => stencil.Change( number ) != number ).ToList();

		if ( changed.Count == 0 || used.Count >= MAX_MASKS )
			return;

		var added = group.Where( step => step.Shape is PaintShape.Clip or PaintShape.Transform || step.IsDrawing ).ToList();
		var white = added.Select( step => step.IsDrawing ? step.Fill( Color.White ) : step ).ToList();
		var black = added.Select( step => step.IsDrawing ? step.Fill( Color.Black ) : step ).ToList();
		var before = new Dictionary<int, Texture>( regions );

		foreach ( var number in changed.Concat( changed.Select( stencil.Change ) ).Distinct().ToList() )
		{
			var mask = Take( area.Size );
			using var painter = Painter.Begin( mask );
			painter.Clear( before.TryGetValue( number, out var old ) && old is null ? Color.White : Color.Black );
			painter.Translate( -area.Position );

			if ( old is not null )
				painter.Texture( old, area, Color.White );

			if ( changed.Contains( number ) )
				PaintReplay.Replay( painter, black );

			foreach ( var source in changed.Where( source => stencil.Change( source ) == number ) )
			{
				if ( before[source] is null )
				{
					PaintReplay.Replay( painter, white );
					continue;
				}

				using var layer = painter.BeginLayer( area, mask: new Painter.Mask( before[source], area, MaskMode.Luminance ) );
				PaintReplay.Replay( painter, white );
			}

			regions[number] = mask;
		}
	}

	private Texture Take( Vector2 size )
	{
		var found = free.Find( texture => texture.Size == size );

		if ( found is null )
			found = Texture.CreateRenderTarget().WithSize( size ).WithFormat( ImageFormat.RGBA8888 ).Create();
		else
			free.Remove( found );

		used.Add( found );
		return found;
	}
}
