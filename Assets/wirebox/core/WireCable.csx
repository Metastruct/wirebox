public sealed class WireCableCleanup : Component
{
	public GameObject Attachment { get; set; }

	protected override void OnDestroy()
	{
		if ( Attachment.IsValid() ) Attachment.Destroy();
		base.OnDestroy();
	}
}

public sealed class WireCable
{
	public GameObject StartPoint { get; set; }
	public GameObject EndPoint { get; set; }

	public WireCable( GameObject startPoint, GameObject endPoint )
	{
		StartPoint = startPoint;
		EndPoint = endPoint;
	}

	/// <summary>
	/// Creates a visual cable between two entities using Sandbox's built-in RopeLook + VerletRope.
	/// Supports slack, rigid mode, custom radius, tint, and rope materials matching RopeTool.
	/// Must be called on the host so the endpoints replicate cleanly.
	/// </summary>
	public static WireCable Create( GameObject inputEnt, Vector3 inputWorldPos, GameObject outputEnt, Vector3 outputWorldPos, Color tint, float radius = 0.6f, string materialPath = null, float slack = 0f, bool rigid = false )
	{
		if ( !inputEnt.IsValid() || !outputEnt.IsValid() ) return null;

		var go1 = new GameObject( false, "wire_cable" );
		go1.Parent = inputEnt;
		go1.LocalPosition = inputEnt.WorldTransform.PointToLocal( inputWorldPos );
		go1.LocalRotation = Rotation.Identity;

		var go2 = new GameObject( false, "wire_cable_end" );
		go2.Parent = outputEnt;
		go2.LocalPosition = outputEnt.WorldTransform.PointToLocal( outputWorldPos );
		go2.LocalRotation = Rotation.Identity;

		var cleanup1 = go1.AddComponent<WireCableCleanup>();
		cleanup1.Attachment = go2;
		var cleanup2 = go2.AddComponent<WireCableCleanup>();
		cleanup2.Attachment = go1;

		var len = MathF.Max( 1.0f, inputWorldPos.Distance( outputWorldPos ) + slack );
		var splineInterpolation = 0;

		if ( !rigid )
		{
			var rope = go1.AddComponent<VerletRope>();
			rope.Attachment = go2;
			rope.LengthOverride = len;
			const int maxSegments = 48;
			int segments = Math.Min( maxSegments, Math.Max( 4, MathX.CeilToInt( len / 16f ) ) );
			rope.SegmentCount = segments;
			rope.Radius = radius;
			splineInterpolation = segments > maxSegments ? 8 : 4;
		}

		RopeLook.AddLine( go1, go2, string.IsNullOrWhiteSpace( materialPath ) ? RopeLook.RopeMaterial : materialPath, radius, tint, splineInterpolation );

		go2.NetworkSpawn( true, null );
		go1.NetworkSpawn( true, null );

		return new WireCable( go1, go2 );
	}

	public void Destroy()
	{
		if ( StartPoint.IsValid() ) StartPoint.Destroy();
		if ( EndPoint.IsValid() ) EndPoint.Destroy();
		StartPoint = null;
		EndPoint = null;
	}
}
