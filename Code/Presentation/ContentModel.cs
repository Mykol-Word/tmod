// a model made from a server's files, with what entities refer to by number
public sealed record ContentModel( Model Model, IReadOnlyDictionary<int, string> Sequences, IReadOnlyList<(string Name, int Choices)> BodyGroups, IReadOnlyList<PhyHull> Hulls )
{
	// shows an entity's choice of body groups, which are packed into one number
	public void SetBody( ModelRenderer renderer, int body )
	{
		foreach ( var (name, choices) in BodyGroups )
		{
			if ( choices > 1 )
				renderer.SetBodyGroup( name, body % choices );

			body /= choices;
		}
	}
}
