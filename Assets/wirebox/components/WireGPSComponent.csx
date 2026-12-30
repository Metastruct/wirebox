[Title( "Wire GPS" )]
[ClassName( "ent_wiregps" )]
public sealed class WireGPSComponent : Component
{
	private WireNode wire;

	protected override void OnEnabled()
	{
		wire = GameObject.GetOrAddComponent<WireNode>();
		wire.RegisterOutput( "X", "float" );
		wire.RegisterOutput( "Y", "float" );
		wire.RegisterOutput( "Z", "float" );
		wire.RegisterOutput( "Position", "vector3" );
		wire.OverlayProvider = () => $"GPS: [{WorldPosition.x:0.#}, {WorldPosition.y:0.#}, {WorldPosition.z:0.#}]";
	}

	protected override void OnFixedUpdate()
	{
		if ( !wire.IsValid() ) return;
		var outPos = wire.GetOutput( "Position" );
		if ( outPos is not null && outPos.value is Vector3 oldValue && oldValue.Equals( WorldPosition ) ) return;

		wire.TriggerOutput( "X", WorldPosition.x );
		wire.TriggerOutput( "Y", WorldPosition.y );
		wire.TriggerOutput( "Z", WorldPosition.z );
		wire.TriggerOutput( "Position", WorldPosition );
	}
}
