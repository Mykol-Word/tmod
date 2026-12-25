using System;

// the pieces of what broke, which only this client has and which go away by themselves
public sealed class Debris
{
	private const int MAX_PIECES = 128;
	private const float MAX_SPEED = 4000;
	private const float LEAST_SIZE = 1;
	private const float BURST = 100;
	private const float SECONDS = 10;
	private const float SPIN = 4;
	private const float PATIENCE = 2;
	private const string TAG = "debris";

	private readonly WorldView world;
	private readonly Queue<GameObject> pieces = new();

	// pieces whose models are still being read, with when they broke off
	private readonly List<(PieceRequest Request, RealTimeSince Age)> waiting = new();

	public Debris( WorldView world )
	{
		this.world = world;
	}

	// throws what is left of a model, away from its middle
	public void Break( in PieceRequest whole )
	{
		foreach ( var piece in FindPieces( whole.Model ) )
		{
			var turn = Rotation.From( whole.Angles.X, whole.Angles.Y, whole.Angles.Z );
			var middle = StandInProps.GetSize( piece.Model )?.Center ?? Vector3.Random;
			Add( whole with { Model = piece.Model, Velocity = (Vector3)whole.Velocity + turn * middle.Normal * piece.Burst, Seconds = piece.Seconds, Spin = Vector3.Random * SPIN } );
		}
	}

	private IEnumerable<MdlPiece> FindPieces( string model )
	{
		return world.Content.Models.Find( model ) is { } real ? real.Details.Pieces : StandInProps.GetPieces( model ).Select( path => new MdlPiece( path, BURST, SECONDS ) );
	}

	// throws the pieces whose models have arrived
	public void Update()
	{
		foreach ( var entry in waiting.Where( entry => !world.Content.Models.IsLoading( entry.Request.Model ) ).ToList() )
		{
			waiting.Remove( entry );

			if ( entry.Age < PATIENCE )
				Add( entry.Request );
		}
	}

	// throws a piece, taking away the oldest if there are too many
	public void Add( in PieceRequest request )
	{
		if ( !float.IsFinite( request.Position.Length() ) || !float.IsFinite( request.Velocity.Length() ) || !(request.Scale > 0) )
			return;

		if ( world.Content.Models.Find( request.Model ) is null && world.Content.Models.IsLoading( request.Model ) )
		{
			if ( waiting.Count < MAX_PIECES )
				waiting.Add( (request, 0) );

			return;
		}

		var holder = new GameObject( world.GameObject, true, "piece" );
		holder.Tags.Add( TAG );
		holder.WorldTransform = new Transform( request.Position, Rotation.From( request.Angles.X, request.Angles.Y, request.Angles.Z ), request.Scale );

		if ( Show( holder, request ) is not { } size )
		{
			holder.Destroy();
			return;
		}

		var solid = holder.AddComponent<BoxCollider>();
		solid.Center = size.Center;
		solid.Scale = Vector3.Max( size.Size, LEAST_SIZE );

		var body = holder.AddComponent<Rigidbody>();
		body.Velocity = ((Vector3)request.Velocity).ClampLength( MAX_SPEED );
		body.AngularVelocity = request.Spin;
		holder.AddComponent<Fading>().Seconds = request.Seconds;

		pieces.Enqueue( holder );

		if ( pieces.Count > MAX_PIECES )
			pieces.Dequeue()?.Destroy();
	}

	// adds what a piece looks like, returning its size or null if there is nothing to see
	private BBox? Show( GameObject holder, in PieceRequest request )
	{
		ModelRenderer renderer;
		BBox size;

		if ( world.Content.Models.Find( request.Model ) is { } real )
		{
			renderer = new GameObject( holder, true, "body" ).AddComponent<ModelRenderer>();
			renderer.Model = real.Model;
			renderer.MaterialGroup = request.Skin > 0 && request.Skin < real.Model.MaterialGroupCount ? real.Model.GetMaterialGroupName( request.Skin ) : null;
			real.SetBody( renderer, request.Body );
			size = real.Model.Bounds;
		}
		else if ( StandInProps.GetSize( request.Model ) is { } known && StandInProps.Show( holder, request.Model, known ) is { } stand_in )
		{
			renderer = stand_in;
			size = known;
		}
		else
		{
			return null;
		}

		renderer.Tint = new Color32( request.Colour.Red, request.Colour.Green, request.Colour.Blue, request.Colour.Alpha );
		return size;
	}
}
