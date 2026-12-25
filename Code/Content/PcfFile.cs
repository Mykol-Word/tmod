// a kind of particles: what makes them, moves them and draws them
public sealed class ParticleDefinition
{
	public DmxElement Values { get; init; }
	public string Name => Values.Name;
	public string Material => Values.GetText( "material" );
	public IEnumerable<DmxElement> Renderers => Values.GetElements( "renderers" );
	public IEnumerable<DmxElement> Operators => Values.GetElements( "operators" );
	public IEnumerable<DmxElement> Initializers => Values.GetElements( "initializers" );
	public IEnumerable<DmxElement> Emitters => Values.GetElements( "emitters" );
	public IEnumerable<DmxElement> Forces => Values.GetElements( "forces" );
	public IEnumerable<DmxElement> Constraints => Values.GetElements( "constraints" );

	// the kinds that are shown along with this one, and after how many seconds
	public IEnumerable<(ParticleDefinition Definition, float Delay)> Children
	{
		get
		{
			foreach ( var link in Values.GetElements( "children" ) )
			{
				if ( link.GetElement( "child" ) is { } child )
					yield return (new ParticleDefinition { Values = child }, link.GetFloat( "delay" ));
			}
		}
	}
}

// a file of particle systems
public static class PcfFile
{
	private const string DEFINITION = "DmeParticleSystemDefinition";

	// returns every kind of particles in a file, throwing if it is malformed
	public static List<ParticleDefinition> Read( byte[] contents )
	{
		return new DmxFile( contents ).Elements.Where( element => element.Type == DEFINITION ).Select( element => new ParticleDefinition { Values = element } ).ToList();
	}
}
