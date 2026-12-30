[Title( "Wire GPS" )]
[ClassName( "ent_wiregps" )]
public sealed class WireGPSComponent : Component
{
	private WireNode wire;

	[Property, Sync( SyncFlags.FromHost ), Hide, Order( 1 ), SignalOutput.Analog( Default = true )]
	public SignalOutput X { get; set; } = new();

	[Property, Sync( SyncFlags.FromHost ), Hide, Order( 2 ), SignalOutput.Analog]
	public SignalOutput Y { get; set; } = new();

	[Property, Sync( SyncFlags.FromHost ), Hide, Order( 3 ), SignalOutput.Analog]
	public SignalOutput Z { get; set; } = new();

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
		var pos = WorldPosition;
		if ( Networking.IsHost )
		{
			X.Emit( this, pos.x );
			Y.Emit( this, pos.y );
			Z.Emit( this, pos.z );
		}

		var outPos = wire.GetOutput( "Position" );
		if ( outPos is not null && outPos.value is Vector3 oldValue && oldValue.Equals( pos ) ) return;

		wire.TriggerOutput( "X", pos.x );
		wire.TriggerOutput( "Y", pos.y );
		wire.TriggerOutput( "Z", pos.z );
		wire.TriggerOutput( "Position", pos );
	}
}
