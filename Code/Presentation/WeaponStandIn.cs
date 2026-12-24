// a shipped weapon shown in place of a gmod one
public sealed record WeaponStandIn( string Folder, string Name, string Prefab, string Icon, string HoldType, Crosshairs.Draw Crosshair, string Shot = null )
{
	public Model WorldModel => Model.Load( $"weapons/{Folder}/w_{Name}.vmdl" );
	public string WorldPath => $"weapons/{Prefab}/{Prefab}_wm.prefab";
	public string ViewPath => $"weapons/{Prefab}/{Prefab}_vm.prefab";
	public string IconPath => $"ui/weapons/{Icon}_icon.png";
}
