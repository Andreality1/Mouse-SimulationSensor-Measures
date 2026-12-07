using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

// Number Panel 1_0: a panel that always faces the camera and shows the number of one simulation size (in mm),
// drawn by the shader "SimulationSensor/Number Panel 1_0" (math, no texture, no lighting). Only the number is shown.
//
// It places itself: beside the middle of the measured side, pushed outward from the part (e.g. outside the LED body)
// by Gap MM. It follows the part when the mouse moves, and the number updates when the Inspector values change.
//
//   Add one:  right-click in the Hierarchy > Simulation Sensor > Number Panel (LED sides)
//             or through the Confirm Changes window (shape "NumberPanel", value = the size, e.g. "LedBodyLength").
// Works with any simulation script that has ": ISimulationSensor_1_0" (any version, any name).
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshRenderer))]
public class NumberPanel_SimulationSensor_1_0 : MonoBehaviour
{
    public const string ShaderName = "SimulationSensor/Number Panel 1_0";
    private const float MmToUnit = 0.1f;
    private const int MaxChars = 8;

    [Header("What it shows")]
    [Tooltip("The simulation size whose number (mm) is shown.")]
    [SerializeField] private SimulationMeasure measure = SimulationMeasure.LedBodyLength;
    [Tooltip("Digits after the decimal point.")]
    [SerializeField, Range(0, 4)] private int decimals = 2;
    [Tooltip("Optional. Empty = the simulation is found by itself. Or drop any object carrying it (e.g. the camera).")]
    [SerializeField] private Object simulation;

    [Header("Place (mm)")]
    [Tooltip("ON: the panel puts itself beside its side and follows the part. It switches OFF by itself as soon as you move the panel by hand (or a confirmed change moves it), so your position is kept. Tick it again to go back to automatic.")]
    [SerializeField] private bool placeAutomatically = true;
    [Tooltip("Height of the panel.")]
    [SerializeField, Min(0.02f)] private float panelHeightMM = 0.35f;
    [Tooltip("Space between the measured side and the nearest corner of the panel (from any camera angle).")]
    [SerializeField, Min(0.0f)] private float gapMM = 0.10f;
    [Tooltip("Used only when the size has no 'outside' direction of its own (the LED sides have one).")]
    [SerializeField] private Vector3 fallbackDirection = Vector3.up;

    [Header("Look (no lighting: shown exactly as set)")]
    [SerializeField] private Color numberColor = new Color(0.05f, 0.05f, 0.05f, 1.0f);
    [SerializeField] private Color panelColor = new Color(1.0f, 1.0f, 1.0f, 1.0f);
    [SerializeField] private Color borderColor = new Color(0.05f, 0.05f, 0.05f, 1.0f);
    [Tooltip("Thickness of the digit strokes, as a share of the digit height.")]
    [SerializeField, Range(0.04f, 0.25f)] private float strokeWidth = 0.14f;
    [Tooltip("Thickness of the border, as a share of the panel height. 0 = no border.")]
    [SerializeField, Range(0.0f, 0.2f)] private float borderWidth = 0.05f;
    [Tooltip("ON: only the digits are drawn (the panel around them is cut away).")]
    [SerializeField] private bool numbersOnly = false;

    [Header("Status (calculated - edits are ignored)")]
    [SerializeField] private float valueMM;
    [SerializeField] private string shownText;
    [SerializeField] private string status;

    private ISimulationSensor_1_0 _sim;
    private Object _simHint;
    private MaterialPropertyBlock _mpb;
    private string _lastText;
    private Vector3 _lastPos, _lastScale;
    private bool _dirty = true;
    private Vector3 _placedPos;     // where the automatic placement last put it
    private bool _placedOnce;

    // Placed right away and kept placed, in the editor too. (In edit mode Unity only calls LateUpdate when something
    // in the scene changes, so without the editor tick the panels kept their old saved positions after a recompile.)
    private void OnEnable()
    {
        _dirty = true;
#if UNITY_EDITOR
        UnityEditor.EditorApplication.update -= EditorTick;
        UnityEditor.EditorApplication.update += EditorTick;
#endif
        Place();
        SimulationSensorLink_1_0.OverlayChanged();
    }

    private void OnDisable()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.update -= EditorTick;
#endif
        SimulationSensorLink_1_0.OverlayChanged();
    }

    private void OnValidate() { _dirty = true; }

#if UNITY_EDITOR
    private void EditorTick()
    {
        if (this == null) { UnityEditor.EditorApplication.update -= EditorTick; return; }
        if (!Application.isPlaying) Place();
    }
#endif

    private void LateUpdate() { Place(); }

    // Sets what it shows from code (menu commands, Confirm Changes window).
    public void Configure(SimulationMeasure m) { measure = m; _dirty = true; }

    // The size this panel shows (the Measurement T finds its panel by this).
    public SimulationMeasure Measure => measure;

    // Set by the Measurement T that owns this panel: the panel's edge sits this far from the measured side.
    public void SetGap(float mm)
    {
        if (Mathf.Abs(gapMM - mm) < 1e-6f) return;
        gapMM = Mathf.Max(mm, 0.0f);
        _dirty = true;
    }

    // Where a stem should end (scene mm): the middle of the panel edge that faces its side when it places itself,
    // or its center when you placed it by hand.
    public Vector3 AnchorMM { get; private set; }

    private ISimulationSensor_1_0 Sim()
    {
        if (SimulationSensorLink_1_0.IsGone(_sim) || _simHint != simulation || (_sim is Behaviour b && !b.isActiveAndEnabled))
        {
            _sim = SimulationSensorLink_1_0.Find(simulation);
            _simHint = simulation;
        }
        return SimulationSensorLink_1_0.IsGone(_sim) ? null : _sim;
    }

    // Puts the panel beside its side of the part and shows the number.
    private void Place()
    {
        ISimulationSensor_1_0 sim = Sim();
        if (sim == null) { status = "No simulation found: the camera needs an enabled simulation script (e.g. Main_SimulationSensor_22_0)."; return; }

        // the number
        sim.GetMeasurement(measure, out Vector3 a, out Vector3 b);
        valueMM = Vector3.Distance(a, b);
        string text = valueMM.ToString("F" + Mathf.Clamp(decimals, 0, 4), System.Globalization.CultureInfo.InvariantCulture);
        if (text.Length > MaxChars) text = text.Substring(0, MaxChars);
        shownText = text;

        // the place: middle of the side, pushed straight out by the gap plus how far the panel reaches in that
        // direction. The panel faces the camera, so its reach is measured along the camera's right / up:
        // pushed sideways it moves half its width, pushed up half its height.
        Vector3 outward = sim.GetMeasurementOutward(measure);
        if (outward == Vector3.zero) outward = fallbackDirection.sqrMagnitude > 1e-8f ? fallbackDirection.normalized : Vector3.up;
        float height = Mathf.Max(panelHeightMM, 0.02f);
        float width = height * PanelAspect(text);
        Camera cam = sim.ViewCamera;
        float reach = cam != null
            ? 0.5f * (Mathf.Abs(Vector3.Dot(outward, cam.transform.right)) * width + Mathf.Abs(Vector3.Dot(outward, cam.transform.up)) * height)
            : 0.5f * Mathf.Sqrt(width * width + height * height);
        Vector3 posMM = (a + b) * 0.5f + outward * (gapMM + reach);

        Vector3 parentScale = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
        Vector3 pos = posMM * MmToUnit;
        Vector3 scale = new Vector3(width * MmToUnit / Mathf.Max(Mathf.Abs(parentScale.x), 1e-9f),
                                    height * MmToUnit / Mathf.Max(Mathf.Abs(parentScale.y), 1e-9f),
                                    height * MmToUnit / Mathf.Max(Mathf.Abs(parentScale.z), 1e-9f));
        // Moved by hand since we last placed it (Move tool, typed Position, Undo, a confirmed change)?
        // Then automatic placement switches off and the hand position is kept.
        if (placeAutomatically && _placedOnce && (transform.position - _placedPos).sqrMagnitude > 1e-14f)
            placeAutomatically = false;

        if (placeAutomatically)
        {
            if (transform.position != pos) transform.position = pos;
            _placedPos = transform.position;
            _placedOnce = true;
        }
        else _placedOnce = false;   // ticking it again places it right away
        AnchorMM = placeAutomatically ? (a + b) * 0.5f + outward * gapMM : transform.position / MmToUnit;
        if (transform.localScale != scale) transform.localScale = scale;   // the size always fits the number

        if (_dirty || text != _lastText || transform.position != _lastPos || scale != _lastScale)
        {
            _dirty = false;
            _lastText = text; _lastPos = transform.position; _lastScale = scale;
            Apply(text);
            SimulationSensorLink_1_0.OverlayChanged();   // the main view restarts its average (no trail)
        }
        transform.hasChanged = false;
        status = "OK - shows " + text + " mm (" + measure + ")" +
                 (placeAutomatically ? ", placed automatically beside its side." : ", at the position you set (Place Automatically is off).");
    }

    // Panel width / height that fits the text with a margin.
    private static float PanelAspect(string text)
    {
        float w = 0.0f;
        foreach (char c in text) w += c == '.' ? 0.32f : c == ' ' ? 0.45f : 0.76f;
        w -= 0.26f;
        return Mathf.Max(w * 0.62f + 0.45f, 1.0f);    // digit height = 0.62 of the panel; 0.45 = side margins
    }

    private static float Code(char c)
    {
        if (c >= '0' && c <= '9') return c - '0';
        if (c == '.') return 10.0f;
        if (c == '-') return 11.0f;
        return 12.0f;
    }

    private void Apply(string text)
    {
        var r = GetComponent<MeshRenderer>();
        if (r == null) return;
        if (_mpb == null) _mpb = new MaterialPropertyBlock();
        float[] codes = new float[MaxChars];
        for (int i = 0; i < MaxChars; i++) codes[i] = i < text.Length ? Code(text[i]) : 12.0f;
        r.GetPropertyBlock(_mpb);
        _mpb.SetVector("_Chars0", new Vector4(codes[0], codes[1], codes[2], codes[3]));
        _mpb.SetVector("_Chars1", new Vector4(codes[4], codes[5], codes[6], codes[7]));
        _mpb.SetFloat("_CharCount", text.Length);
        _mpb.SetColor("_TextColor", numberColor);
        _mpb.SetColor("_BackColor", panelColor);
        _mpb.SetColor("_BorderColor", borderColor);
        _mpb.SetFloat("_Stroke", strokeWidth);
        _mpb.SetFloat("_Border", borderWidth);
        _mpb.SetFloat("_CutBackground", numbersOnly ? 1.0f : 0.0f);
        r.SetPropertyBlock(_mpb);
        r.receiveShadows = false;

        // the shader turns the quad toward the camera; a cube-shaped box keeps Unity from hiding it when seen from the side
        Vector3 s = transform.lossyScale;
        float big = Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), 1e-6f);
        r.localBounds = new Bounds(Vector3.zero, new Vector3(big / Mathf.Max(Mathf.Abs(s.x), 1e-9f), big / Mathf.Max(Mathf.Abs(s.y), 1e-9f), big / Mathf.Max(Mathf.Abs(s.z), 1e-9f)) * 1.5f);
    }

#if UNITY_EDITOR
    // The shared material (found anywhere in the project, or made once in <add-on folder>/Materials).
    public static Material GetMaterial()
    {
        return SimulationSensor_AddOnPaths_1_0.GetOrCreateMaterial("NumberPanel_SimulationSensor_1_0", ShaderName);
    }

    // Creates a number panel in the open scene showing the size 'm'.
    public static GameObject Create(string name, SimulationMeasure m, Transform parent = null)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = string.IsNullOrEmpty(name) ? "Number " + m : name;
        Collider col = go.GetComponent<Collider>();
        if (col != null) Object.DestroyImmediate(col);
        if (parent != null) go.transform.SetParent(parent, false);
        Undo.RegisterCreatedObjectUndo(go, "Create Number Panel");
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = GetMaterial();
        r.receiveShadows = false;
        go.AddComponent<NumberPanel_SimulationSensor_1_0>().Configure(m);
        return go;
    }

    [MenuItem("GameObject/Simulation Sensor/Number Panel (LED sides)", false, 15)]
    private static void CreateLedSides()
    {
        var root = new GameObject("LED Sides");
        Undo.RegisterCreatedObjectUndo(root, "Create LED side numbers");
        Create("LED Length", SimulationMeasure.LedBodyLength, root.transform);
        Create("LED Width", SimulationMeasure.LedBodyWidth, root.transform);
        Create("LED Height", SimulationMeasure.LedBodyHeight, root.transform);
        Selection.activeObject = root;
    }
#endif
}
