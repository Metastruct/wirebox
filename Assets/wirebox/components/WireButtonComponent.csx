[Title( "Wire Button" )]
[ClassName( "ent_wirebutton" )]
public sealed class WireButtonComponent : Component, Component.IPressable
{
	[Property, Sync( SyncFlags.FromHost ), Hide, SignalOutput.Bool( Default = true )]
	public SignalOutput Pressed { get; set; } = new();

	[Sync( SyncFlags.FromHost )] public bool On { get; set; } = false;
	[Sync( SyncFlags.FromHost ), Property] public bool IsToggle { get; set; } = false;
	[Sync( SyncFlags.FromHost ), Property] public float ValueOn { get; set; } = 1f;
	[Sync( SyncFlags.FromHost ), Property] public float ValueOff { get; set; } = 0f;

	private WireNode wire;
	private GameObject worldPresser;

	// Visual feedback state (mirrors base ButtonEntity's Cap + Travel bone approach,
	// with animation/material-group priority and tint only as a last resort for static props).
	private Model visualModel;
	private SkinnedModelRenderer skinned;
	private GameObject animBone;
	private Vector3 boneRestPos;
	private Rotation boneRestRot;
	private Vector3 bonePressOffset;
	private Rotation bonePressRotOffset = Rotation.Identity;
	private bool hasModelAnimation;
	private bool hasBoneAnimation;
	private bool hasMaterialGroups;
	private float animBlend;
	private bool? lastVisualOn;
	private bool lastSyncedOn;

	protected override void OnEnabled()
	{
		wire = GameObject.GetOrAddComponent<WireNode>();
		wire.RegisterOutput( "On", "bool" );
		wire.RegisterOutput( "Value", "float" );
		wire.RegisterOutput( "Entity", "gameobject" );
		wire.TriggerOutput( "On", On );
		wire.TriggerOutput( "Value", On ? ValueOn : ValueOff );
		wire.OverlayProvider = () => $"Button ({(IsToggle ? "Toggle" : "Hold")}): {(On ? $"ON ({ValueOn:0.##})" : $"OFF ({ValueOff:0.##})")}";
		lastSyncedOn = On;
	}

	protected override void OnDisabled()
	{
		if ( Networking.IsHost )
		{
			On = false;
			Pressed.Emit( this, false );
			EmitWireState( null );
		}
		worldPresser = null;
	}

	protected override void OnFixedUpdate()
	{
		if ( Networking.IsHost )
			Pressed.Emit( this, On );
	}

	private void EmitWireState( GameObject presser )
	{
		wire ??= GameObject.GetOrAddComponent<WireNode>();
		wire.TriggerOutput( "On", On );
		wire.TriggerOutput( "Value", On ? ValueOn : ValueOff );
		if ( presser.IsValid() ) wire.TriggerOutput( "Entity", presser );
	}

	private void SetupVisuals( Model model )
	{
		visualModel = model;
		skinned = GetComponent<SkinnedModelRenderer>();
		animBone = null;
		bonePressOffset = Vector3.Zero;
		bonePressRotOffset = Rotation.Identity;
		hasModelAnimation = false;
		hasBoneAnimation = false;
		hasMaterialGroups = model.MaterialGroupCount > 1;
		lastVisualOn = null;
		animBlend = On ? 1f : 0f;

		if ( !skinned.IsValid() ) return;

		if ( model.AnimationCount > 0 )
		{
			hasModelAnimation = true;
			return;
		}

		var name = (model.Name ?? "").ToLowerInvariant();
		string boneName = null;
		if ( name.Contains( "button_slider" ) )
		{
			boneName = "button_slider_switch";
			bonePressOffset = new Vector3( -11.2f, 0f, 0f );
		}
		else if ( name.Contains( "button_01" ) )
		{
			boneName = "switch";
			bonePressRotOffset = Rotation.FromYaw( -53.5f );
		}
		else if ( name.Contains( "button_03" ) )
		{
			boneName = "switch";
			bonePressRotOffset = Rotation.FromPitch( -87.2f );
		}
		else if ( name.Contains( "button_06" ) )
		{
			boneName = "switch";
			bonePressRotOffset = Rotation.FromYaw( 30f );
		}
		else if ( name.Contains( "button_04" ) )
		{
			boneName = "hand";
			bonePressRotOffset = Rotation.FromYaw( -90f );
		}
		else if ( name.Contains( "button_05" ) )
		{
			boneName = "button";
			bonePressOffset = new Vector3( -1.8f, 0f, 0f );
		}
		else if ( name.Contains( "combinebutton" ) )
		{
			boneName = "button";
			bonePressOffset = new Vector3( -1.2f, 0f, 0f );
		}
		else if ( model.Bones?.AllBones?.Any( b => b.Name == "button" ) == true )
		{
			boneName = "button";
			bonePressOffset = Vector3.Down * 1.25f;
		}
		else if ( model.Bones?.AllBones?.Any( b => b.Name == "switch" ) == true )
		{
			boneName = "switch";
			bonePressRotOffset = Rotation.FromYaw( -45f );
		}

		if ( boneName is not null )
		{
			skinned.CreateBoneObjects = true;
			var bone = skinned.GetBoneObject( boneName );
			if ( bone.IsValid() )
			{
				bone.Flags |= GameObjectFlags.ProceduralBone;
				animBone = bone;
				boneRestPos = bone.LocalPosition;
				boneRestRot = bone.LocalRotation;
				hasBoneAnimation = true;
			}
		}
	}

	private void UpdateVisuals()
	{
		var renderer = GetComponent<ModelRenderer>();
		var model = GetComponent<Prop>()?.Model ?? renderer?.Model;
		if ( model is null || model.IsError ) return;

		if ( model != visualModel )
			SetupVisuals( model );

		if ( hasBoneAnimation && animBone.IsValid() )
		{
			var target = On ? 1f : 0f;
			animBlend = animBlend.LerpTo( target, MathF.Min( 1f, Time.Delta * 18f ) );
			animBone.LocalPosition = boneRestPos + bonePressOffset * animBlend;
			animBone.LocalRotation = Rotation.Slerp( boneRestRot, boneRestRot * bonePressRotOffset, animBlend );
		}

		if ( lastVisualOn == On ) return;
		var hadPrevious = lastVisualOn.HasValue;
		lastVisualOn = On;

		if ( hadPrevious )
			Sound.Play( On ? "flashlight-on" : "flashlight-off", WorldPosition );

		if ( hasModelAnimation && skinned.IsValid() && model.AnimationCount > 0 )
		{
			var idx = On && model.AnimationCount > 1 ? 1 : 0;
			skinned.Sequence.Name = model.GetAnimationName( idx );
			skinned.Sequence.Time = 0f;
		}

		if ( hasMaterialGroups && renderer.IsValid() )
		{
			renderer.MaterialGroup = model.GetMaterialGroupName( On ? 1 : 0 );
		}

		if ( !hasModelAnimation && !hasBoneAnimation && !hasMaterialGroups && renderer.IsValid() )
		{
			renderer.Tint = On ? Color.Green : Color.Red;
		}
	}

	protected override void OnPreRender()
	{
		if ( hasBoneAnimation && animBone.IsValid() )
		{
			animBone.LocalPosition = boneRestPos + bonePressOffset * animBlend;
			animBone.LocalRotation = Rotation.Slerp( boneRestRot, boneRestRot * bonePressRotOffset, animBlend );
		}
	}

	protected override void OnUpdate()
	{
		if ( lastSyncedOn != On )
		{
			lastSyncedOn = On;
			EmitWireState( null );
		}

		UpdateVisuals();
	}

	IPressable.Tooltip? IPressable.GetTooltip( IPressable.Event e )
	{
		var title = IsToggle ? "Toggle" : "Press";
		return new IPressable.Tooltip( title, "touch_app", null );
	}

	bool IPressable.CanPress( IPressable.Event e ) => Enabled;

	bool IPressable.Press( IPressable.Event e )
	{
		PressFromWorld( e.Source?.GameObject );
		return true;
	}

	bool IPressable.Pressing( IPressable.Event e ) => !IsToggle;

	void IPressable.Release( IPressable.Event e )
	{
		ReleaseFromWorld( e.Source?.GameObject );
	}

	[Rpc.Host]
	private void PressFromWorld( GameObject presser )
	{
		if ( !presser.IsValid() ) return;
		if ( presser.Network.Owner != Rpc.Caller ) return;

		worldPresser = presser;
		On = IsToggle ? !On : true;
		lastSyncedOn = On;
		EmitWireState( presser );
		UpdateVisuals();
	}

	[Rpc.Host]
	private void ReleaseFromWorld( GameObject presser )
	{
		if ( IsToggle ) return;
		if ( !presser.IsValid() ) return;
		if ( presser.Network.Owner != Rpc.Caller ) return;
		if ( worldPresser.IsValid() && presser != worldPresser ) return;

		On = false;
		worldPresser = null;
		lastSyncedOn = On;
		EmitWireState( null );
		UpdateVisuals();
	}

	// Kept for direct script/test callers.
	public void SetOn( bool on, GameObject presser = null )
	{
		if ( !Networking.IsHost ) return;
		On = on;
		lastSyncedOn = On;
		EmitWireState( presser );
		UpdateVisuals();
	}
}
