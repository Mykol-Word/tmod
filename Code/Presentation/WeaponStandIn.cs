// a shipped weapon shown in place of a gmod one
public sealed record WeaponStandIn( string Folder, string Name, string Graph, string Icon, string HoldType, Crosshairs.Draw Crosshair, float ViewFov = 90 )
{
	public Model WorldModel => Model.Load( $"weapons/{Folder}/w_{Name}.vmdl" );
	public Model ViewModel => Model.Load( $"weapons/{Folder}/v_{Name}.vmdl" );
	public string GraphPath => $"weapons/{Graph}/animations/{Graph}.ag";
	public string IconPath => $"ui/weapons/{Icon}_icon.png";
}
