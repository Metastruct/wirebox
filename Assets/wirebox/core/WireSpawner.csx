public sealed class WireSpawner
{
	public static GameObject CreateProp( string title, string modelPath, string fallbackModel, Transform transform, ToolMode.SelectionPoint point, bool noWeld )
	{
		var model = Model.Load( string.IsNullOrWhiteSpace( modelPath ) ? fallbackModel : modelPath ) ?? Model.Cube;

		var go = new GameObject( false, title );
		go.Tags.Add( "removable" );
		go.Tags.Add( "solid" );
		go.WorldTransform = transform;

		var prop = go.AddComponent<Prop>();
		prop.Model = model;

		if ( !noWeld && point.GameObject.IsValid() && !point.IsWorld )
		{
			var joint = go.AddComponent<FixedJoint>();
			joint.Attachment = Joint.AttachmentMode.LocalFrames;
			joint.LocalFrame2 = point.GetWeldFrame( transform );
			joint.LocalFrame1 = new Transform();
			joint.AngularFrequency = 0;
			joint.LinearFrequency = 0;
			joint.Body = point.GameObject;
			joint.EnableCollision = false;
		}

		return go;
	}

	public static void DrawGhost( string modelPath, string fallbackModel, ToolMode.SelectionPoint point )
	{
		if ( !point.IsValid() ) return;
		var model = Model.Load( string.IsNullOrWhiteSpace( modelPath ) ? fallbackModel : modelPath );
		if ( model is null ) return;
		var surface = point.WorldTransform();
		point.GameObject.DebugOverlay.Model( model, Color.White.WithAlpha( 0.65f ), transform: new Transform( surface.Position, surface.Rotation ) );
	}
}
