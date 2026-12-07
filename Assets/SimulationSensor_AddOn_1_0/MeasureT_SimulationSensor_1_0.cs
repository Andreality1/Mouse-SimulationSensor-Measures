using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

// Measurement T 1_0 - THE STANDARD DIMENSION OBJECT of this project.
// Every size we show (the LED now; later the inside of the chip sensor and the rest of the mouse) uses this one object.
//
// DEFINITION (how a dimension is presented):
//
//                 [ 3.20 ]           1. Number panel: the size in mm, always facing the camera (Number Panel 1_0).
//                     |              2. Stem: from the top bar straight out to the panel's edge. Stem Length MM,
//                     |                 the SAME for every dimension (default 0.10 mm).
//        |------------+------------| 3. Top bar: along the measured side, from its first end point EXACTLY to its
//        |                         |    last one. Its length IS the size, so the number visibly covers the whole side.
//        +=========================+ 4. End ticks: across both ends, from the part's surface at the end points out
//            the measured side            past the bar (as in architectural / mechanical drawings).
//
//   - Bar, stem and ticks: rectangular prisms (Unity cubes), Thickness MM square, one flat color per dimension,
//     no lighting, no shading (shader "SimulationSensor/Solid Color 1_0").
//   - Everything sits Clearance MM outside the part, on the side the simulation calls "outward" for that size,
//     so the traced part never hides it. All of it is placed in the traced view by the depth buffer.
//   - It follows the part (mouse motion, Inspector values) by itself, in the editor and in Play.
//   - One T = one complete dimension: if no number panel shows its size yet, the T makes one as its child.
//
// TO MEASURE SOMETHING NEW (e.g. a part inside the chip):
//   1. add its name at the END of SimulationMeasure (SimulationSensor_Link_1_0.cs),
//   2. in the simulation script, return its two end points in GetMeasurement and its outward side in
//      GetMeasurementOutward,
//   3. add a Measurement T for it (Confirm Changes window: shape "MeasureT", value = the new name).
//
//   Add:  right-click in the Hierarchy > Simulation Sensor > Measurement T (LED sides)
//         or through the Confirm Changes window (shape "MeasureT", value = the size, e.g. "LedBodyLength").
// The prisms are children named "Top Bar", "Stem", "End Tick A" and "End Tick B" (made again if deleted).
[ExecuteAlways]
[DisallowMultipleComponent]
public class MeasureT_SimulationSensor_1_0 : MonoBehaviour
{
    public const string ShaderName = "SimulationSensor/Solid Color 1_0";
    private const float MmToUnit = 0.1f;

    [Header("What it measures")]
    [SerializeField] private SimulationMeasure measure = SimulationMeasure.LedBodyLength;
    [Tooltip("The number panel the stem goes to. Empty = the panel showing the same size is found by itself.")]
    [SerializeField] private NumberPanel_SimulationSensor_1_0 panel;
    [Tooltip("Optional. Empty = the simulation is found by itself.")]
    [SerializeField] private Object simulation;

    [Header("Look (mm)")]
    [Tooltip("Thickness of both prisms (square cross-section).")]
    [SerializeField, Min(0.005f)] private float thicknessMM = 0.04f;
    [Tooltip("Space between the part's surface and the top bar, so the bar is not hidden inside the part.")]
    [SerializeField, Min(0.0f)] private float clearanceMM = 0.01f;
    [SerializeField] private bool showStem = true;
    [Tooltip("Visible stem: from the outer face of the top bar to the edge of the number panel. Keep it the same on every T. The T places its number panel at this distance.")]
    [SerializeField, Min(0.0f)] private float stemLengthMM = 0.10f;
    [Tooltip("ON: if no number panel shows this size, the T makes one (as its child), so one T is one complete dimension.")]
    [SerializeField] private bool makePanelIfMissing = true;
    [Tooltip("Short marks across both ends of the top bar (like a technical drawing), showing exactly where the size starts and stops.")]
    [SerializeField] private bool showEndTicks = true;
    [Tooltip("Length of each end mark. It starts at the part's surface, right at the end point, and runs out past the top bar.")]
    [SerializeField, Min(0.01f)] private float endTickLengthMM = 0.2f;
    [SerializeField] private Color color = new Color(0.95f, 0.3f, 0.2f, 1.0f);

    [Header("Status (calculated - edits are ignored)")]
    [SerializeField] private float barLengthMM;
    [SerializeField] private string status;

    private ISimulationSensor_1_0 _sim;
    private Object _simHint;
    private Transform _bar, _stem;
    private MaterialPropertyBlock _mpb;
    private Vector3 _lastBarPos, _lastStemPos;

    public void Configure(SimulationMeasure m, Color c) { measure = m; color = c; }

    private void OnEnable()
    {
#if UNITY_EDITOR
        EditorApplication.update -= EditorTick;
        EditorApplication.update += EditorTick;
#endif
        Place();
        SimulationSensorLink_1_0.OverlayChanged();
    }

    private void OnDisable()
    {
#if UNITY_EDITOR
        EditorApplication.update -= EditorTick;
#endif
        SimulationSensorLink_1_0.OverlayChanged();
    }

#if UNITY_EDITOR
    private void EditorTick()
    {
        if (this == null) { EditorApplication.update -= EditorTick; return; }
        if (!Application.isPlaying) Place();
    }
#endif

    private void LateUpdate() { Place(); }

    private ISimulationSensor_1_0 Sim()
    {
        if (SimulationSensorLink_1_0.IsGone(_sim) || _simHint != simulation || (_sim is Behaviour b && !b.isActiveAndEnabled))
        {
            _sim = SimulationSensorLink_1_0.Find(simulation);
            _simHint = simulation;
        }
        return SimulationSensorLink_1_0.IsGone(_sim) ? null : _sim;
    }

    private NumberPanel_SimulationSensor_1_0 Panel()
    {
        if (panel != null && panel.Measure == measure) return panel;
        foreach (var p in FindObjectsOfType<NumberPanel_SimulationSensor_1_0>())
            if (p.Measure == measure) return p;
        return null;
    }

    private Transform Prism(string childName)
    {
        Transform t = transform.Find(childName);
        if (t == null)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = childName;
            Collider col = go.GetComponent<Collider>();
            if (col != null) { if (Application.isPlaying) Destroy(col); else DestroyImmediate(col); }
            go.transform.SetParent(transform, false);
            t = go.transform;
        }
        var r = t.GetComponent<MeshRenderer>();
#if UNITY_EDITOR
        if (r.sharedMaterial == null || r.sharedMaterial.shader == null || r.sharedMaterial.shader.name != ShaderName) r.sharedMaterial = GetMaterial();
#endif
        r.receiveShadows = false;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;   // keeps it in the camera depth texture
        if (_mpb == null) _mpb = new MaterialPropertyBlock();
        r.GetPropertyBlock(_mpb);
        _mpb.SetColor("_Color", color);
        r.SetPropertyBlock(_mpb);
        return t;
    }

    // Puts a prism from p to q (scene mm) with a square cross-section; 'up' turns it around its length.
    private void Lay(Transform t, Vector3 p, Vector3 q, Vector3 up, float thick)
    {
        Vector3 d = q - p;
        float len = d.magnitude;
        if (len < 1e-6f) { t.gameObject.SetActive(false); return; }
        t.gameObject.SetActive(true);
        if (Vector3.Cross(d, up).sqrMagnitude < 1e-10f) up = Mathf.Abs(d.normalized.y) < 0.9f ? Vector3.up : Vector3.right;
        t.position = (p + q) * 0.5f * MmToUnit;
        t.rotation = Quaternion.LookRotation(d / len, up);
        Vector3 ps = t.parent != null ? t.parent.lossyScale : Vector3.one;
        t.localScale = new Vector3(thick * MmToUnit / Mathf.Max(Mathf.Abs(ps.x), 1e-9f),
                                   thick * MmToUnit / Mathf.Max(Mathf.Abs(ps.y), 1e-9f),
                                   len * MmToUnit / Mathf.Max(Mathf.Abs(ps.z), 1e-9f));
    }

    private void Place()
    {
        ISimulationSensor_1_0 sim = Sim();
        if (sim == null) { status = "No simulation found."; return; }

        sim.GetMeasurement(measure, out Vector3 a, out Vector3 b);
        Vector3 outward = sim.GetMeasurementOutward(measure);
        if (outward == Vector3.zero) outward = Vector3.up;
        barLengthMM = Vector3.Distance(a, b);

        // top bar: exactly from a to b, moved just outside the part's surface
        float t = Mathf.Max(thicknessMM, 0.005f);
        Vector3 lift = outward * (t * 0.5f + clearanceMM);
        _bar = Prism("Top Bar");
        Lay(_bar, a + lift, b + lift, outward, t);

        // end ticks: across each end of the bar, from the part's surface at the end point out past the bar
        Transform tickA = Prism("End Tick A"), tickB = Prism("End Tick B");
        if (showEndTicks)
        {
            Vector3 from = outward * clearanceMM;
            Vector3 to = outward * (clearanceMM + Mathf.Max(endTickLengthMM, t));
            Lay(tickA, a + from, a + to, (b - a).normalized, t);
            Lay(tickB, b + from, b + to, (b - a).normalized, t);
        }
        else { tickA.gameObject.SetActive(false); tickB.gameObject.SetActive(false); }

        // number panel: the one showing this size, or a new one (child of this T) if there is none
        NumberPanel_SimulationSensor_1_0 p = Panel();
#if UNITY_EDITOR
        if (p == null && makePanelIfMissing && !Application.isPlaying)
            p = NumberPanel_SimulationSensor_1_0.Create(name + " Number", measure, transform).GetComponent<NumberPanel_SimulationSensor_1_0>();
#endif
        // its edge goes Stem Length beyond the bar's outer face (the panel places itself at that gap)
        float stem = Mathf.Max(stemLengthMM, 0.0f);
        if (p != null) p.SetGap(clearanceMM + t + stem);

        // stem: from the outer face of the bar (middle) to the panel's edge
        _stem = Prism("Stem");
        Vector3 barOuter = (a + b) * 0.5f + outward * (clearanceMM + t);
        if (showStem && p != null) Lay(_stem, barOuter, p.AnchorMM, (b - a).normalized, t);
        else _stem.gameObject.SetActive(false);

        if (_bar.position != _lastBarPos || _stem.position != _lastStemPos)
        {
            _lastBarPos = _bar.position; _lastStemPos = _stem.position;
            SimulationSensorLink_1_0.OverlayChanged();   // the main view restarts its average (no trail)
        }
        status = "OK - top bar " + barLengthMM.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + " mm along " + measure +
                 (p == null ? "; no number panel for this size, so no stem."
                            : "; stem " + stem.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + " mm to '" + p.name + "'.");
    }

#if UNITY_EDITOR
    // The shared material (found anywhere in the project, or made once in <add-on folder>/Materials).
    public static Material GetMaterial()
    {
        return SimulationSensor_AddOnPaths_1_0.GetOrCreateMaterial("SolidColor_SimulationSensor_1_0", ShaderName);
    }

    // Default colors: one per LED side, so the three T's are easy to tell apart.
    public static Color DefaultColor(SimulationMeasure m)
    {
        switch (m)
        {
            case SimulationMeasure.LedBodyLength: return new Color(0.95f, 0.30f, 0.20f, 1.0f);   // red
            case SimulationMeasure.LedBodyWidth:  return new Color(0.20f, 0.80f, 0.30f, 1.0f);   // green
            case SimulationMeasure.LedBodyHeight: return new Color(0.25f, 0.50f, 1.00f, 1.0f);   // blue
            default:                              return new Color(0.95f, 0.75f, 0.20f, 1.0f);   // yellow
        }
    }

    public static GameObject Create(string name, SimulationMeasure m)
    {
        var go = new GameObject(string.IsNullOrEmpty(name) ? "T " + m : name);
        Undo.RegisterCreatedObjectUndo(go, "Create Measurement T");
        go.AddComponent<MeasureT_SimulationSensor_1_0>().Configure(m, DefaultColor(m));
        return go;
    }

    [MenuItem("GameObject/Simulation Sensor/Measurement T (LED sides)", false, 16)]
    private static void CreateLedSides()
    {
        Create("LED Length T", SimulationMeasure.LedBodyLength);
        Create("LED Width T", SimulationMeasure.LedBodyWidth);
        Selection.activeObject = Create("LED Height T", SimulationMeasure.LedBodyHeight);
    }
#endif
}
