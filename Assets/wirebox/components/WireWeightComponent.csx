[Title( "Wire Weight" )]
[ClassName( "ent_wireweight" )]
public sealed class WireWeightComponent : Component
{
	[Sync, Property] public float Weight { get; set; } = 100;
	private WireNode wire;

	[SignalInput( Name = "Weight", Default = true )]
	public void SetWeight( float value ) => wire?.ReceiveSignal( "Weight", value );

	protected override void OnEnabled()
	{
		wire = GameObject.GetOrAddComponent<WireNode>();
		wire.RegisterInputFloat( "Weight", val => UpdateMass( val ), Weight );
		wire.OverlayProvider = () => $"Weight: {Weight:0.#}";
		UpdateMass( Weight );
	}

	private void UpdateMass( float val )
	{
		if ( val.AlmostEqual( 0 ) ) val = 0.1f;
		Weight = val;

		var rigid = GetComponent<Rigidbody>();
		if ( !rigid.IsValid() || !rigid.PhysicsBody.IsValid() ) return;

		var body = rigid.PhysicsBody;
		body.Mass = MathF.Abs( Weight );
		body.GravityScale = MathF.Abs( body.GravityScale ) * (Weight < 0 ? -1f : 1f);
		body.Sleeping = false;
	}
}
