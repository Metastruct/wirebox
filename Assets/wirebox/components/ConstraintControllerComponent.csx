[Title( "Wire Constraint Controller" )]
[ClassName( "ent_wireconstraintcontroller" )]
public sealed class ConstraintControllerComponent : Component
{
	[Property] public Joint TargetJoint { get; set; }
	private WireNode wire;

	[SignalInput( Name = "On", Default = true )]
	public void SetOn( bool value ) => wire?.TriggerInput( "On", value );

	Joint ResolveJoint()
	{
		if ( TargetJoint.IsValid() ) return TargetJoint;
		return GetComponentInParent<Joint>();
	}

	protected override void OnEnabled()
	{
		wire = GameObject.GetOrAddComponent<WireNode>();
		wire.OverlayProvider = () =>
		{
			var j = ResolveJoint();
			return j.IsValid() ? $"Constraint Controller ({j.GetType().Name})" : "Constraint Controller (No Joint)";
		};

		var joint = ResolveJoint();
		if ( !joint.IsValid() ) return;

		wire.RegisterInputBool( "On", value =>
		{
			var j = ResolveJoint();
			if ( !j.IsValid() ) return;
			if ( value && !j.Enabled && j is FixedJoint ) j.Attachment = Joint.AttachmentMode.Auto;
			j.Enabled = value;
		}, joint.Enabled );

		if ( joint is SpringJoint spring )
		{
			wire.RegisterInputFloat( "Length", v => { if ( spring.IsValid() ) spring.MaxLength = v; }, spring.MaxLength );
			wire.RegisterInputFloat( "Damping", v => { if ( spring.IsValid() ) spring.Damping = v; }, spring.Damping );
			wire.RegisterInputFloat( "Strength", v => { if ( spring.IsValid() ) spring.Frequency = v; }, spring.Frequency );
			wire.RegisterInputFloat( "Retract", v => { if ( spring.IsValid() ) spring.MaxLength = MathF.Max( 1f, spring.MaxLength - v ); } );
			wire.RegisterInputFloat( "Extend", v => { if ( spring.IsValid() ) spring.MaxLength += v; } );
		}
		else if ( joint is HingeJoint axis )
		{
			wire.RegisterInputFloat( "Friction", v => { if ( axis.IsValid() ) axis.Friction = v; }, axis.Friction );
			wire.RegisterInputFloat( "TargetAngle", v =>
			{
				if ( !axis.IsValid() ) return;
				axis.Motor = HingeJoint.MotorMode.TargetAngle;
				axis.TargetAngle = Angles.NormalizeAngle( v );
			}, axis.TargetAngle );
		}
		else if ( joint is BallJoint ball )
		{
			wire.RegisterInputFloat( "Friction", v => { if ( ball.IsValid() ) ball.Friction = v; }, ball.Friction );
		}
	}
}
