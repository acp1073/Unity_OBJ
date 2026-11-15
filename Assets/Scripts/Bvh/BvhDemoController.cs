using System;
using System.IO;
using UnityEngine;

public sealed class BvhDemoController : MonoBehaviour
{
    private const int PreviewLayer = 31;
    private GameObject returnTarget;
    private ObjOrbitCamera viewerOrbit;
    private bool orbitWasEnabled;
    private Camera previewCamera;
    private Material lineMaterial;
    private Transform skeleton;
    private Transform grid;
    private BvhClip clip;
    private Vector3[] positions;
    private Quaternion[] rotations;
    private LineRenderer[] bones;
    private LineRenderer[] markers;
    private Vector3 origin;
    private Vector3 cameraTarget;
    private float fitScale;
    private float size = 1f;
    private float stride = 1f;
    private float speed = 1f;
    private float yaw = 22f;
    private float pitch = 15f;
    private float distance = 6f;
    private double playhead;
    private bool playing;
    private bool loop = true;
    private bool follow = true;
    private bool ground = true;
    private string path = "";
    private string clipName = "";
    private string error = "";

    public void Initialize(GameObject viewer)
    {
        returnTarget = viewer;
        Camera main = Camera.main;
        viewerOrbit = main == null ? null : main.GetComponent<ObjOrbitCamera>();
        if (viewerOrbit != null)
        {
            orbitWasEnabled = viewerOrbit.enabled;
            viewerOrbit.enabled = false;
        }
        previewCamera = new GameObject("BVH Camera").AddComponent<Camera>();
        previewCamera.transform.SetParent(transform, false);
        previewCamera.depth = 100;
        previewCamera.cullingMask = 1 << PreviewLayer;
        previewCamera.clearFlags = CameraClearFlags.SolidColor;
        previewCamera.backgroundColor = new Color(0.035f, 0.055f, 0.08f);
        previewCamera.fieldOfView = 42;
        previewCamera.farClipPlane = 500;
        lineMaterial = new Material(Shader.Find("Sprites/Default"));

        grid = new GameObject("Ground Grid").transform;
        grid.SetParent(transform, false);
        for (int i = -12; i <= 12; i++)
        {
            MakeLine(grid, "Grid X", new Color(0.22f, 0.3f, 0.37f), 0.012f)
                .SetPositions(new[] { new Vector3(-12, 0, i), new Vector3(12, 0, i) });
            MakeLine(grid, "Grid Z", new Color(0.22f, 0.3f, 0.37f), 0.012f)
                .SetPositions(new[] { new Vector3(i, 0, -12), new Vector3(i, 0, 12) });
        }
        LoadSample();
    }

    private void LoadSample()
    {
        TextAsset sample = Resources.Load<TextAsset>("BvhDemo/WalkDemo");
        if (sample == null)
        {
            error = "Built-in sample is missing.";
            return;
        }
        Load(sample.text, "WalkDemo (built-in)");
    }

    private void LoadPath()
    {
        try
        {
            string file = path.Trim().Trim('"');
            Load(File.ReadAllText(file), Path.GetFileName(file));
        }
        catch (Exception e)
        {
            error = e.Message;
        }
    }

    private void Load(string source, string name)
    {
        BvhClip parsed;
        try
        {
            parsed = BvhClip.Parse(source);
        }
        catch (FormatException e)
        {
            error = e.Message;
            return;
        }
        if (skeleton != null)
        {
            skeleton.gameObject.SetActive(false);
            Destroy(skeleton.gameObject);
        }
        clip = parsed;
        clipName = name;
        error = "";
        int count = clip.Joints.Count;
        positions = new Vector3[count];
        rotations = new Quaternion[count];
        bones = new LineRenderer[count];
        markers = new LineRenderer[count];
        clip.Evaluate(0, positions, rotations);
        Bounds bounds = new Bounds(positions[0], Vector3.zero);
        foreach (Vector3 p in positions) bounds.Encapsulate(p);
        origin = new Vector3(positions[0].x, bounds.min.y, positions[0].z);
        fitScale = 2.6f / Mathf.Max(0.001f, Mathf.Max(bounds.size.y, Mathf.Max(bounds.size.x, bounds.size.z)));
        skeleton = new GameObject("BVH Skeleton").transform;
        skeleton.SetParent(transform, false);
        for (int i = 0; i < count; i++)
        {
            BvhClip.Joint joint = clip.Joints[i];
            if (joint.Parent >= 0)
                bones[i] = MakeLine(skeleton, joint.Name + " Bone", new Color(0.25f, 0.8f, 1f), 0.042f);
            markers[i] = MakeLine(skeleton, joint.Name, joint.IsEndSite ? Color.white : new Color(1f, 0.68f, 0.24f), 0.073f);
            markers[i].numCapVertices = 6;
        }
        playhead = 0;
        playing = clip.FrameCount > 1;
        DrawPose();
    }

    private LineRenderer MakeLine(Transform parent, string objectName, Color color, float width)
    {
        var child = new GameObject(objectName) { layer = PreviewLayer };
        child.transform.SetParent(parent, false);
        var line = child.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.sharedMaterial = lineMaterial;
        line.positionCount = 2;
        line.startColor = line.endColor = color;
        line.widthMultiplier = width;
        return line;
    }

    private int CurrentFrame => Math.Min(clip.FrameCount - 1, (int)playhead);

    private void Update()
    {
        if (clip == null || !playing) return;
        playhead += (double)Time.unscaledDeltaTime * speed / clip.FrameTime;
        if (playhead >= clip.FrameCount)
        {
            playhead = loop ? playhead % clip.FrameCount : clip.FrameCount - 1;
            if (!loop) playing = false;
        }
        DrawPose();
    }

    private void DrawPose()
    {
        if (clip == null) return;
        clip.Evaluate(CurrentFrame, positions, rotations, stride);
        float scale = fitScale * size;
        // Keep the alignment from frame one so later jumps and foot lifts survive.
        Vector3 offset = origin;
        if (!ground) offset.y = 0;
        for (int i = 0; i < positions.Length; i++)
            positions[i] = (positions[i] - offset) * scale;
        for (int i = 0; i < positions.Length; i++)
        {
            if (bones[i] != null)
            {
                bones[i].SetPosition(0, positions[clip.Joints[i].Parent]);
                bones[i].SetPosition(1, positions[i]);
                bones[i].widthMultiplier = 0.042f * size;
            }
            markers[i].SetPosition(0, positions[i] - Vector3.up * 0.018f * size);
            markers[i].SetPosition(1, positions[i] + Vector3.up * 0.018f * size);
            markers[i].widthMultiplier = 0.073f * size;
        }
        cameraTarget = new Vector3(follow ? positions[0].x : 0, 1.3f * size, follow ? positions[0].z : 0);
        grid.position = new Vector3(Mathf.Round(cameraTarget.x), 0, Mathf.Round(cameraTarget.z));
    }

    private void LateUpdate()
    {
        Quaternion orbit = Quaternion.Euler(pitch, yaw, 0);
        Vector3 center = cameraTarget - orbit * Vector3.right * distance * 0.18f;
        previewCamera.transform.SetPositionAndRotation(center - orbit * Vector3.forward * distance, orbit);
    }

    private void OnGUI()
    {
        float uiScale = Mathf.Clamp(Mathf.Min(Screen.width / 850f, Screen.height / 510f), 0.55f, 2f);
        Matrix4x4 previous = GUI.matrix;
        GUI.matrix = Matrix4x4.Scale(new Vector3(uiScale, uiScale, 1));
        var panel = new Rect(14, 14, 320, 450);
        GUILayout.BeginArea(panel, GUI.skin.box);
        GUILayout.Label("BVH Motion Capture");
        GUILayout.Label("Open a .bvh file or play the built-in sample.");
        path = GUILayout.TextField(path);
        GUILayout.BeginHorizontal();
#if UNITY_EDITOR
        if (GUILayout.Button("Browse..."))
        {
            string selected = UnityEditor.EditorUtility.OpenFilePanel("Open BVH", "", "bvh");
            if (selected.Length != 0) { path = selected; LoadPath(); }
        }
#endif
        if (GUILayout.Button("Load path")) LoadPath();
        if (GUILayout.Button("Sample")) LoadSample();
        GUILayout.EndHorizontal();
        if (clip != null)
        {
            GUILayout.Label(clipName);
            GUILayout.Label($"{clip.Joints.Count} nodes  |  {clip.FrameCount} frames  |  {1f / clip.FrameTime:F1} FPS");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(playing ? "Pause" : "Play"))
            {
                if (!playing && playhead >= clip.FrameCount - 1) playhead = 0;
                playing = !playing;
            }
            if (GUILayout.Button("< Frame")) Seek(CurrentFrame - 1);
            if (GUILayout.Button("Frame >")) Seek(CurrentFrame + 1);
            if (GUILayout.Button("Rewind")) Seek(0);
            GUILayout.EndHorizontal();
            GUILayout.Label($"Frame {CurrentFrame + 1}/{clip.FrameCount}   ({CurrentFrame * clip.FrameTime:F2} s)");
            if (clip.FrameCount > 1)
            {
                int seek = Mathf.RoundToInt(GUILayout.HorizontalSlider(CurrentFrame, 0, clip.FrameCount - 1));
                if (seek != CurrentFrame) Seek(seek);
            }
            GUILayout.BeginHorizontal();
            loop = GUILayout.Toggle(loop, "Loop");
            follow = GUILayout.Toggle(follow, "Follow root");
            ground = GUILayout.Toggle(ground, "Align ground");
            GUILayout.EndHorizontal();
            speed = Slider("Playback speed", speed, 0.25f, 2f);
            size = Slider("Skeleton scale", size, 0.25f, 2f);
            stride = Slider("Horizontal motion", stride, 0f, 2f);
            if (GUI.changed) DrawPose();
        }
        if (error.Length != 0) GUILayout.Label(error);
        GUILayout.FlexibleSpace();
        GUILayout.Label("Right drag: orbit   |   Wheel: zoom");
        if (GUILayout.Button("Back to OBJ Viewer"))
        {
            gameObject.SetActive(false);
            if (returnTarget != null) returnTarget.SetActive(true);
            Destroy(gameObject);
        }
        GUILayout.EndArea();
        Event pointer = Event.current;
        if (!panel.Contains(pointer.mousePosition))
        {
            if (pointer.type == EventType.MouseDrag && pointer.button == 1)
            {
                yaw += pointer.delta.x * 0.4f;
                pitch = Mathf.Clamp(pitch - pointer.delta.y * 0.4f, -75, 75);
                pointer.Use();
            }
            if (pointer.type == EventType.ScrollWheel)
            {
                distance = Mathf.Clamp(distance * Mathf.Exp(pointer.delta.y * 0.07f), 1f, 40f);
                pointer.Use();
            }
        }
        GUI.matrix = previous;
    }

    private void Seek(int frame)
    {
        playing = false;
        playhead = Mathf.Clamp(frame, 0, clip.FrameCount - 1);
        DrawPose();
    }

    private static float Slider(string label, float value, float min, float max)
    {
        GUILayout.Label($"{label}  {value:F2}x");
        return GUILayout.HorizontalSlider(value, min, max);
    }

    private void OnDestroy()
    {
        if (viewerOrbit != null) viewerOrbit.enabled = orbitWasEnabled;
        if (lineMaterial != null) Destroy(lineMaterial);
    }
}
