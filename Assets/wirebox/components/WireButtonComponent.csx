[Title( "Wire Button" )]
[ClassName( "ent_wirebutton" )]
public sealed class WireButtonComponent : Component, Component.IPressable
{
	[Property, Sync( SyncFlags.FromHost ), Hide, SignalOutput.Bool( Default = true )]
	public SignalOutput Pressed { get; set; } = new();

	protected override void OnFixedUpdate()
	{
		if ( Networking.IsHost ) Pressed.Emit( this, On );
	}

	[Sync] public bool On { get; set; } = false;
	[Sync, Property] public bool IsToggle { get; set; } = false;

	private WireNode wire;
	private Connection pressedConnection;

	protected override void OnEnabled()
	{
		wire = GameObject.GetOrAddComponent<WireNode>();
		wire.RegisterOutput( "On", "bool" );
		wire.OverlayProvider = () => $"Button ({(IsToggle ? "Toggle" : "Hold")}): {(On ? "ON" : "OFF")}";
	}

	protected override void OnUpdate()
	{
		if ( Connection.Local == pressedConnection && !Input.Down( "use" ) )
		{
			SetOn( false );
			pressedConnection = null;
		}
	}

	bool IPressable.CanPress( IPressable.Event e ) => true;

	bool IPressable.Press( IPressable.Event e )
	{
		SetOn( !On );
		if ( !IsToggle ) pressedConnection = e.Source.Network.Owner;
		return true;
	}

	void IPressable.Release( IPressable.Event e )
	{
		if ( !IsToggle )
		{
			SetOn( false );
			pressedConnection = null;
		}
	}

	[Rpc.Broadcast]
	public void SetOn( bool on )
	{
		On = on;
		var renderer = GetComponent<ModelRenderer>();
		if ( renderer.IsValid() && renderer.Model is not null )
		{
			if ( renderer.Model.MaterialGroupCount > 1 )
				renderer.MaterialGroup = renderer.Model.GetMaterialGroupName( On ? 1 : 0 );
			else
				renderer.Tint = On ? Color.Green : Color.Red;
		}
		wire ??= GameObject.GetOrAddComponent<WireNode>();
		wire.TriggerOutput( "On", On );
		Sound.Play( On ? "flashlight-on" : "flashlight-off", WorldPosition );
	}
}
