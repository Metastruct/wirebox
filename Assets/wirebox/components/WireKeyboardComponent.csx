[Title( "Wire Keyboard" )]
[ClassName( "ent_wirekeyboard" )]
public sealed class WireKeyboardComponent : Component, Component.IPressable
{
	private static readonly string[] InputButtons =
	[
		"Forward", "Backward", "Left", "Right",
		"Attack1", "Attack2", "Reload", "Drop",
		"Jump", "Run", "Walk", "Duck",
		"Score", "Menu", "Flashlight", "View", "Voice",
		"Slot1", "Slot2", "Slot3", "Slot4", "Slot5", "Slot6", "Slot7", "Slot8", "Slot9"
	];

	private WireNode wire;
	private Player activePlayer;
	private Vector3 lockedPosition;

	protected override void OnEnabled()
	{
		wire = GameObject.GetOrAddComponent<WireNode>();
		wire.RegisterOutput( "Active", "bool" );
		wire.RegisterOutput( "Move", "vector3" );
		wire.RegisterOutput( "Eyes", "vector3" );
		wire.RegisterOutput( "MouseWheel", "float" );
		foreach ( var name in InputButtons ) wire.RegisterOutput( name, "bool" );
		wire.OverlayProvider = () => $"Wire Keyboard ({(activePlayer.IsValid() ? "Active" : "Idle")})";
	}

	bool IPressable.CanPress( IPressable.Event e ) => true;

	bool IPressable.Press( IPressable.Event e )
	{
		var player = e.Source?.GameObject?.GetComponentInParent<Player>();
		if ( !player.IsValid() ) player = Scene.GetAllComponents<Player>().FirstOrDefault( p => !p.IsProxy );
		if ( !player.IsValid() ) return false;

		if ( !activePlayer.IsValid() ) EnableKeyboard( player );
		else if ( activePlayer == player ) DisableKeyboard();
		return true;
	}

	private void EnableKeyboard( Player player )
	{
		activePlayer = player;
		lockedPosition = player.WorldPosition;
		wire?.TriggerOutput( "Active", true );
	}

	private void DisableKeyboard()
	{
		if ( activePlayer.IsValid() && wire.IsValid() )
		{
			foreach ( var name in InputButtons ) wire.TriggerOutput( name, false );
		}
		if ( wire.IsValid() ) wire.TriggerOutput( "Active", false );
		activePlayer = null;
	}

	protected override void OnDisabled()
	{
		DisableKeyboard();
		base.OnDisabled();
	}

	protected override void OnUpdate()
	{
		if ( !activePlayer.IsValid() || !activePlayer.IsLocalPlayer || !wire.IsValid() ) return;

		if ( Input.EscapePressed )
		{
			Input.EscapePressed = false;
			DisableKeyboard();
			return;
		}

		activePlayer.WorldPosition = lockedPosition;

		foreach ( var name in InputButtons )
		{
			var newState = Input.Down( name );
			var output = wire.GetOutput( name );
			if ( output is not null && !Equals( output.value, newState ) )
				wire.TriggerOutput( name, newState );
		}

		var eyes = Scene.Camera.IsValid() ? Scene.Camera.WorldRotation.Forward : activePlayer.WorldRotation.Forward;
		wire.TriggerOutput( "Eyes", eyes );
		wire.TriggerOutput( "Move", Input.AnalogMove.WithZ( (Input.Down( "Duck" ) ? -1f : 0f) + (Input.Down( "Jump" ) ? 1f : 0f) ) );
		wire.TriggerOutput( "MouseWheel", Input.MouseWheel.y );
	}
}
