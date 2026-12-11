using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Builds the RPG-7: copies the model, material and texture it needs out of the (untracked) Low Poly Weapons pack
/// into Assets/weapons/guns/RPG7, then makes the launcher prefab (held model and world pickup), the rocket projectile,
/// its sounds and the weapon data. Tools ▸ Devils Harvest ▸ Build RPG. Re-running rebuilds them in place (GUIDs kept).
/// </summary>
public static class RpgBuilder
{
    private const string Pack = "Assets/AssetPacks/Low Poly Weapons VOL.1";
    private const string Root = "Assets/weapons/guns/RPG7";
    public const string DataPath = Root + "/Data/RPG7Data.asset";
    public const string ModelPath = Root + "/Prefabs/SM_RPG7.prefab";
    public const string RocketPath = Root + "/Prefabs/RPG Rocket.prefab";
    private const string AkPath = "Assets/weapons/guns/AK47/AK47Data.asset";
    private const string DynamitePath = "Assets/weapons/explosives/Dynamite.prefab";
    private const int Rate = 44100;

    [MenuItem("Tools/Devils Harvest/Build RPG")]
    public static void Build()
    {
        foreach (var folder in new[] { "Models", "Materials", "Prefabs", "Data", "Audio" })
            if (!AssetDatabase.IsValidFolder(Root + "/" + folder))
            {
                if (!AssetDatabase.IsValidFolder(Root)) AssetDatabase.CreateFolder("Assets/weapons/guns", "RPG7");
                AssetDatabase.CreateFolder(Root, folder);
            }

        // ---------------------------------------------------------------- the model, copied out of the pack
        string fbx = Root + "/Models/RPG7.fbx", texturePath = Root + "/Materials/RPG7 Texture.png", materialPath = Root + "/Materials/RPG7.mat";
        if (AssetDatabase.LoadMainAssetAtPath(fbx) == null && !AssetDatabase.CopyAsset(Pack + "/Models/RPG7.fbx", fbx))
        { Debug.LogError("RPG builder: couldn't copy " + Pack + "/Models/RPG7.fbx"); return; }
        if (AssetDatabase.LoadMainAssetAtPath(texturePath) == null) AssetDatabase.CopyAsset(Pack + "/Textures_Guns.png", texturePath);
        if (AssetDatabase.LoadMainAssetAtPath(materialPath) == null) AssetDatabase.CopyAsset(Pack + "/Gun_MAT.mat", materialPath);
        var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
        if (material != null && texture != null)
        {
            if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", texture);
            if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", texture);
            EditorUtility.SetDirty(material);
        }
        var meshes = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Mesh>().ToArray();
        Mesh body = meshes.FirstOrDefault(m => m.name == "RPG7"), warhead = meshes.FirstOrDefault(m => m.name == "Rocket"),
             trigger = meshes.FirstOrDefault(m => m.name == "Trigger");
        if (body == null || warhead == null) { Debug.LogError("RPG builder: RPG7 / Rocket meshes not found in " + fbx); return; }

        var ak = AssetDatabase.LoadAssetAtPath<WeaponData>(AkPath);
        var dynamite = AssetDatabase.LoadAssetAtPath<GameObject>(DynamitePath)?.GetComponent<DynamiteCharge>();

        // sized against the AK (the RPG-7 is a little longer): the same ratio for the world copy and the held one
        float akLength = 2.355f, akRootScale = 3f, akHeldScale = 2f;
        if (ak != null && ak.ModelPrefab != null)
        {
            var akRenderer = ak.ModelPrefab.GetComponentInChildren<Renderer>();
            if (akRenderer != null) akLength = Mathf.Max(akRenderer.bounds.size.x, akRenderer.bounds.size.z);
            akRootScale = ak.ModelPrefab.transform.localScale.x;
            akHeldScale = ak.equippedScale.x;
        }
        const float rpgLength = 1.51f; // tube plus the warhead sticking out, at scale 1
        float worldScale = akLength * 1.08f / rpgLength;
        float heldScale = worldScale * akHeldScale / akRootScale;

        // ---------------------------------------------------------------- sounds
        var launch = Sound(Root + "/Audio/RPG Launch.wav", LaunchSound());
        var motor = Sound(Root + "/Audio/RPG Rocket Motor.wav", MotorSound());
        var reload = Sound(Root + "/Audio/RPG Reload.wav", ReloadSound());

        // ---------------------------------------------------------------- weapon data (made first: the pickup points at it)
        var data = AssetDatabase.LoadAssetAtPath<WeaponData>(DataPath);
        if (data == null) { data = ScriptableObject.CreateInstance<WeaponData>(); AssetDatabase.CreateAsset(data, DataPath); }

        // ---------------------------------------------------------------- the rocket
        var rocketRoot = new GameObject("RPG Rocket");
        try
        {
            var rb = rocketRoot.AddComponent<Rigidbody>();
            rb.useGravity = false;
            rb.mass = 2f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var capsule = rocketRoot.AddComponent<CapsuleCollider>();
            capsule.direction = 2;
            capsule.radius = .06f;
            capsule.height = .5f;
            capsule.center = new Vector3(0f, 0f, .05f);
            rocketRoot.AddComponent<Projectile>();

            var model = new GameObject("Warhead", typeof(MeshFilter), typeof(MeshRenderer));
            model.transform.SetParent(rocketRoot.transform, false);
            model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f); // the mesh points down -Z
            model.transform.localPosition = new Vector3(0f, 0f, -.29f);     // its middle on the root
            model.GetComponent<MeshFilter>().sharedMesh = warhead;
            model.GetComponent<MeshRenderer>().sharedMaterial = material;

            var flame = new GameObject("Motor Glow", typeof(Light)).GetComponent<Light>();
            flame.transform.SetParent(rocketRoot.transform, false);
            flame.transform.localPosition = new Vector3(0f, 0f, -.5f);
            flame.type = LightType.Point;
            flame.color = new Color(1f, .55f, .2f);
            flame.range = 4f;
            flame.intensity = 3f;
            flame.shadows = LightShadows.None;

            var trail = SmokeTrail(rocketRoot.transform);

            var motorSource = rocketRoot.AddComponent<AudioSource>();
            motorSource.clip = motor;
            motorSource.loop = true;
            motorSource.playOnAwake = false;
            motorSource.spatialBlend = 1f;
            motorSource.rolloffMode = AudioRolloffMode.Linear;
            motorSource.minDistance = 2f;
            motorSource.maxDistance = 45f;
            motorSource.volume = .7f;

            var rocket = rocketRoot.AddComponent<RocketProjectile>();
            rocket.trail = trail;
            rocket.motor = motorSource;
            if (dynamite != null)
            {
                rocket.explosionFx = dynamite.explosionFx;
                rocket.explosionSound = dynamite.explosionSound;
            }
            PrefabUtility.SaveAsPrefabAsset(rocketRoot, RocketPath);
        }
        finally { Object.DestroyImmediate(rocketRoot); }

        // ---------------------------------------------------------------- the launcher (held model and world pickup)
        var launcher = new GameObject("SM_RPG7");
        try
        {
            launcher.transform.localScale = Vector3.one * worldScale;
            var tube = new GameObject("RPG7", typeof(MeshFilter), typeof(MeshRenderer));
            tube.transform.SetParent(launcher.transform, false);
            // the mesh's muzzle is down -Z: turn it to face forward, and put the grip on the pivot
            tube.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            tube.transform.localPosition = new Vector3(0f, .033f, -.145f);
            tube.GetComponent<MeshFilter>().sharedMesh = body;
            tube.GetComponent<MeshRenderer>().sharedMaterial = material;
            var head = new GameObject("Rocket", typeof(MeshFilter), typeof(MeshRenderer));
            head.transform.SetParent(tube.transform, false);
            head.transform.localPosition = new Vector3(0f, .003f, 0f);
            head.GetComponent<MeshFilter>().sharedMesh = warhead;
            head.GetComponent<MeshRenderer>().sharedMaterial = material;
            if (trigger != null)
            {
                var pull = new GameObject("Trigger", typeof(MeshFilter), typeof(MeshRenderer));
                pull.transform.SetParent(tube.transform, false);
                pull.transform.localPosition = new Vector3(0f, -.033f, -.145f);
                pull.GetComponent<MeshFilter>().sharedMesh = trigger;
                pull.GetComponent<MeshRenderer>().sharedMaterial = material;
            }

            var box = launcher.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 0f, -.03f);
            box.size = new Vector3(.14f, .3f, 1.5f);
            var rb = launcher.AddComponent<Rigidbody>();
            rb.mass = 7f;
            var pickup = launcher.AddComponent<WeaponPickup>();
            var so = new SerializedObject(pickup);
            so.FindProperty("weaponData").objectReferenceValue = data;
            so.ApplyModifiedPropertiesWithoutUndo();
            launcher.AddComponent<RpgRocketVisual>().rocket = head;

            PrefabUtility.SaveAsPrefabAsset(launcher, ModelPath);
        }
        finally { Object.DestroyImmediate(launcher); }

        // ---------------------------------------------------------------- weapon data
        var so2 = new SerializedObject(data);
        so2.FindProperty("itemName").stringValue = "RPG-7";
        so2.FindProperty("itemPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        so2.FindProperty("iconRotation").vector3Value = ak != null ? ak.IconRotation : new Vector3(12f, -32f, 0f);
        so2.ApplyModifiedPropertiesWithoutUndo();
        data.useType = WeaponUseType.Gun;
        data.spawnType = WeaponSpawnType.Bullet;
        data.damage = 150f;
        data.cooldown = 1.1f;
        data.maxAmmo = 8;
        data.magazineSize = 1;
        data.reloadDuration = 2.4f;
        data.sightStyle = GunSightStyle.Iron;
        data.sightReference = new Vector3(0f, .17f, .2f);
        data.aimFieldOfViewScale = .82f;
        data.recoilDegrees = 5f;
        data.automatic = false;
        data.projectilePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RocketPath);
        data.projectileSpeed = 38f;
        data.equippedPosition = Vector3.zero;
        data.equippedRotation = Vector3.zero;
        data.equippedScale = Vector3.one * heldScale;
        data.useSound = new SoundEffect { clips = new[] { launch }, volume = 1f };
        data.reloadSound = new SoundEffect { clips = new[] { reload }, volume = .9f };
        if (ak != null)
        {
            data.equipSound = ak.equipSound;
            data.emptySound = ak.emptySound;
        }
        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssets();
        Debug.Log("Built the RPG-7: " + DataPath + " (world scale " + worldScale.ToString("0.00") + ", held " + heldScale.ToString("0.00") + ")");
    }

    private static ParticleSystem SmokeTrail(Transform parent)
    {
        var go = new GameObject("Smoke Trail", typeof(ParticleSystem));
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(0f, 0f, -.55f);
        var ps = go.GetComponent<ParticleSystem>();
        var main = ps.main;
        main.duration = 1f;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.2f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(.2f, .6f);
        main.startSize = new ParticleSystem.MinMaxCurve(.25f, .45f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(.75f, .72f, .68f, .55f), new Color(.5f, .48f, .45f, .45f));
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 400;
        main.playOnAwake = true;
        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.rateOverDistance = 9f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = .04f;
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, .6f, 1f, 2.4f));
        var colour = ps.colorOverLifetime;
        colour.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(new Color(1f, .7f, .35f), 0f), new GradientColorKey(Color.white, .08f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(.9f, 0f), new GradientAlphaKey(.5f, .3f), new GradientAlphaKey(0f, 1f) });
        colour.color = fade;
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        // the same soft particle material the dynamite's explosion uses, if there is one
        var dynamite = AssetDatabase.LoadAssetAtPath<GameObject>(DynamitePath)?.GetComponent<DynamiteCharge>();
        var fxRenderer = dynamite != null && dynamite.explosionFx != null ? dynamite.explosionFx.GetComponentInChildren<ParticleSystemRenderer>() : null;
        renderer.sharedMaterial = fxRenderer != null ? fxRenderer.sharedMaterial : AssetDatabase.GetBuiltinExtraResource<Material>("Default-Particle.mat");
        return ps;
    }

    // ================================================================================================ sounds

    private static AudioClip Sound(string path, float[] samples)
    {
        float peak = 0f;
        foreach (float v in samples) peak = Mathf.Max(peak, Mathf.Abs(v));
        float gain = peak > 0f ? .9f / peak : 1f;
        using (var stream = new FileStream(path, FileMode.Create))
        using (var writer = new BinaryWriter(stream))
        {
            int bytes = samples.Length * 2;
            writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); writer.Write(36 + bytes);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); writer.Write(16); writer.Write((short)1); writer.Write((short)1);
            writer.Write(Rate); writer.Write(Rate * 2); writer.Write((short)2); writer.Write((short)16);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("data")); writer.Write(bytes);
            foreach (float v in samples) writer.Write((short)Mathf.RoundToInt(Mathf.Clamp(v * gain, -1f, 1f) * short.MaxValue));
        }
        AssetDatabase.ImportAsset(path);
        return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
    }

    private static readonly System.Random Noise = new System.Random(41);
    private static float N() => (float)Noise.NextDouble() * 2f - 1f;

    /// <summary>The launch: a hollow thump out of the tube, then the motor's roar tearing away.</summary>
    private static float[] LaunchSound()
    {
        var s = new float[(int)(Rate * 1.6f)];
        float low = 0f, band = 0f;
        for (int i = 0; i < s.Length; i++)
        {
            float t = i / (float)Rate;
            float thump = Mathf.Sin(2f * Mathf.PI * (55f + 90f * Mathf.Exp(-t * 30f)) * t) * Mathf.Exp(-t * 9f);
            float n = N();
            low += (n - low) * Mathf.Lerp(.5f, .08f, Mathf.Clamp01(t / 1.2f));       // the roar darkens as it flies off
            band += (low - band) * .2f;
            float roar = (low - band * .6f) * Mathf.Clamp01(t * 25f) * Mathf.Exp(-t * 2.2f) * 1.6f;
            float crack = n * Mathf.Exp(-t * 70f) * .8f;
            s[i] = thump * 1.1f + roar + crack;
        }
        return s;
    }

    /// <summary>The rocket motor in flight (loops): a rough, rumbling hiss.</summary>
    private static float[] MotorSound()
    {
        var s = new float[Rate];
        float low = 0f, rumble = 0f;
        for (int i = 0; i < s.Length; i++)
        {
            float n = N();
            low += (n - low) * .25f;
            rumble += (n - rumble) * .02f;
            float flutter = .8f + .2f * Mathf.Sin(2f * Mathf.PI * 23f * i / Rate);
            s[i] = (low * .7f + rumble * 3f) * flutter;
        }
        // cross-fade the ends so it loops without a click
        int fade = Rate / 20;
        for (int i = 0; i < fade; i++)
        {
            float k = i / (float)fade;
            s[i] = s[i] * k + s[s.Length - fade + i] * (1f - k);
        }
        System.Array.Resize(ref s, s.Length - fade);
        return s;
    }

    /// <summary>Reloading: a rocket slid into the tube and locked with two clacks.</summary>
    private static float[] ReloadSound()
    {
        var s = new float[(int)(Rate * 1.2f)];
        float low = 0f;
        for (int i = 0; i < s.Length; i++)
        {
            float t = i / (float)Rate;
            float n = N();
            low += (n - low) * .12f;
            float slide = t > .15f && t < .65f ? low * .5f * Mathf.Sin(Mathf.PI * (t - .15f) / .5f) : 0f;
            s[i] = slide;
        }
        foreach (float at in new[] { .7f, .95f })
            for (int j = 0; j < Rate / 15; j++)
            {
                int i = (int)(at * Rate) + j;
                if (i >= s.Length) break;
                float t = j / (float)Rate;
                s[i] += (N() * .6f + Mathf.Sin(2f * Mathf.PI * 1400f * t) * .5f) * Mathf.Exp(-t * 120f);
            }
        return s;
    }
}
