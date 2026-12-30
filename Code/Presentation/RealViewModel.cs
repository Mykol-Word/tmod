using System;

// shows the view model the server gave for a weapon, animated and placed the way its scripts want
public sealed class RealViewModel
{
	private const string BODY_FOV = "ViewModelFOV";
	private const float STANDARD_FOV = 54;
	private const float ANSWER_SECONDS = 1;
	private const float MIN_FOV = 5;
	private const float MAX_FOV = 170;

	private readonly GameObject holder;

	// what is flattened to look like it is seen with another field of view
	private readonly GameObject body;
	private readonly SkinnedModelRenderer renderer;
	private readonly BorrowedArms arms;
	private readonly BonePose pose;
	private readonly LuaEntity weapon;
	private readonly LuaImages images;
	private int sequence = -1;
	private int parity;
	private int restarts;
	private int unanswered;
	private RealTimeSince since_restart;
	private readonly AnimationEvents events = new();

	private ClientLua Lua => images.Lua;

	public ContentModel Model { get; }
	public SkinnedModelRenderer Renderer => renderer;

	public RealViewModel( GameObject parent, ContentModel model, LuaImages images, LuaEntity weapon )
	{
		Model = model;
		this.images = images;
		this.weapon = weapon;
		holder = new GameObject( parent, true, "real view model" );
		body = new GameObject( holder, true, "body" );
		renderer = body.AddComponent<SkinnedModelRenderer>();
		renderer.Model = model.Model;
		renderer.UseAnimGraph = false;
		renderer.RenderType = ModelRenderer.ShadowRenderType.Off;
		pose = new BonePose( renderer ) { Unstretched = holder };
		arms = BorrowedArms.Create( renderer, pose );
	}

	public void Delete()
	{
		holder.Destroy();
	}

	// moves the model to where the camera is now and plays what the weapon does
	public void Refresh( CameraComponent camera, ViewModelMotion motion, Vector3 velocity, bool is_on_ground, float field_of_view )
	{
		var view = SequenceApi.GetViewModel( Lua );
		Animate( view );
		Model.SetLook( renderer, images, view );

		var eyes = camera.WorldTransform;
		var (vertical, lateral) = is_on_ground ? motion.GetBob( velocity ) : default;
		var bob = GetNumber( "BobScale", 1 );
		var place = eyes.Position + motion.GetSway( eyes.Rotation ) * GetNumber( "SwayScale", 1 );
		place += (eyes.Rotation.Forward + Vector3.Up) * vertical * bob * 0.1f + eyes.Rotation.Right * lateral * bob * 0.8f;

		var look = ShownWorld.ToVector( eyes.Rotation );
		var (position, angles) = Lua.GetViewModelPlace( eyes.Position, look, place, look );

		// a narrower view than the camera's looks like the model is flatter towards it
		var wanted = GetNumber( BODY_FOV, STANDARD_FOV ).Clamp( MIN_FOV, MAX_FOV );
		var depth = MathF.Tan( wanted.DegreeToRadian() / 2 ) / MathF.Tan( field_of_view.DegreeToRadian() / 2 );
		var side = weapon.Table["ViewModelFlip"].IsTrue ? -1 : 1;
		var local = eyes.ToLocal( new Transform( position, Rotation.From( angles.X, angles.Y, angles.Z ) ) );
		body.WorldTransform = eyes.WithScale( new Vector3( depth, side, 1 ) ).ToWorld( local );
		pose.Update( Lua, view );
		arms?.Update();
	}

	// gives the model lua's own look
	public void SetSurface( Color colour, Material material )
	{
		renderer.Tint = colour;
		renderer.MaterialOverride = material;
	}

	// shows or hides the model and the arms that hold it
	public void Show( bool is_shown, bool has_arms )
	{
		renderer.Enabled = is_shown;
		arms?.Show( has_arms );
	}

	// returns where one of the model's bones is in the world, or null if it has none by that name
	public Transform? GetBone( string name )
	{
		return pose.GetPlace( name );
	}

	// returns where one of the model's attachments is in the world, or null if it has none by that name
	public Transform? GetAttachment( string name )
	{
		return renderer.GetAttachment( name );
	}

	// starts an animation when lua or the server does, whoever is first
	private void Animate( LuaEntity view )
	{
		var wanted = (int)EntityApi.GetNumber( view, "m_nSequence" );
		var sent = view.Source.GetInt( "m_nNewSequenceParity" );
		var starts = wanted != sequence;

		if ( view.Restarts != restarts )
		{
			starts = true;
			unanswered = since_restart > ANSWER_SECONDS ? 1 : unanswered + 1;
			since_restart = 0;
		}
		else if ( sent != parity && (unanswered == 0 || since_restart > ANSWER_SECONDS) )
		{
			starts = true;
		}

		if ( sent != parity )
			unanswered = Math.Max( 0, unanswered - 1 );

		restarts = view.Restarts;
		parity = sent;
		renderer.Sequence.PlaybackRate = (float)EntityApi.GetNumber( view, "m_flPlaybackRate", false, 1 );

		// what is not on screen yet has nothing to animate
		if ( !renderer.SceneModel.IsValid() )
		{
			sequence = -1;
			return;
		}

		if ( !Model.Sequences.TryGetValue( wanted, out var found ) )
			return;

		if ( !starts )
		{
			events.Follow( Lua, view, weapon, wanted, found, found.Events.Count > 0 ? renderer.Sequence.TimeNormalized : 0 );
			return;
		}

		sequence = wanted;
		renderer.Sequence.Name = found.Name;
		renderer.Sequence.Looping = found.IsLooping;
		renderer.Sequence.TimeNormalized = 0;
		events.Follow( Lua, view, weapon, wanted, found, 0, true );
	}

	private float GetNumber( string key, float standard )
	{
		return weapon.Table[key].TryNumber( out var number ) ? (float)number : standard;
	}
}
