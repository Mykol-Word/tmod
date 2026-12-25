// ends the connection to a server along with the scene it is played in
public sealed class SessionSystem : GameObjectSystem<SessionSystem>
{
	public SessionSystem( Scene scene ) : base( scene )
	{
	}

	public override void Dispose()
	{
		ServerSession.Leave( Scene );
		base.Dispose();
	}
}
