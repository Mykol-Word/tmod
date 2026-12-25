// cuts a part of a model off along a plane
public static class ModelCut
{
	private const string PLANE = "CutPlane";

	// shows only the side of a plane its normal points to, or all of the model if there is no plane
	public static void Apply( ModelRenderer renderer, StageCut? cut )
	{
		if ( !renderer.SceneObject.IsValid() )
			return;

		renderer.SceneObject.Attributes.Set( PLANE, cut is { } plane ? new Vector4( (Vector3)plane.Normal, plane.Distance ) : Vector4.Zero );
	}
}
