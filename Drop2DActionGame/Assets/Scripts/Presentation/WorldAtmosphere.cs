using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Drop
{
    // 洞窟の空気: 全体の明るさと色を場所(バイオーム)に合わせて変え、カメラのまわりに漂う粒を出す
    // 祠は金色のほこり、菌糸の洞は青緑の胞子、熾火の坑道は舞い上がる火の粉
    public class WorldAtmosphere : MonoBehaviour
    {
        [SerializeField] private StageGenerator stage;
        [SerializeField] private Light2D globalLight;
        [SerializeField] private float brightness = 0.3f;
        [SerializeField] private float particlesPerSecond = 14f;

        private ParticleSystem motes;
        private Color currentAmbient = Color.white;
        private Biome lastBiome = (Biome)(-1);

        private void Start()
        {
            if (stage == null) stage = FindAnyObjectByType<StageGenerator>();
            if (globalLight == null)
            {
                foreach (var l in FindObjectsByType<Light2D>())
                    if (l.lightType == Light2D.LightType.Global) globalLight = l;
            }
            var cam = Camera.main;
            if (cam != null)
            {
                cam.backgroundColor = new Color(0.03f, 0.03f, 0.05f);
                motes = CreateMotes(cam.transform);
            }
        }

        private void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null || stage == null || !stage.IsGenerated) return;
            var biome = stage.BiomeAt(cam.transform.position.x);
            var target = Ambient(biome);
            currentAmbient = Color.Lerp(currentAmbient, target, Time.deltaTime * 1.5f);
            if (globalLight != null)
            {
                globalLight.color = currentAmbient;
                globalLight.intensity = brightness;
            }
            if (biome != lastBiome && motes != null)
            {
                lastBiome = biome;
                SetMotes(biome);
            }
            if (motes != null)
            {
                var shape = motes.shape;
                float h = cam.orthographicSize * 2f;
                shape.scale = new Vector3(h * cam.aspect + 6f, h + 4f, 1f);
            }
        }

        private static Color Ambient(Biome biome)
        {
            switch (biome)
            {
                case Biome.Fungal: return new Color(0.55f, 0.8f, 0.85f);
                case Biome.Ember: return new Color(0.95f, 0.65f, 0.55f);
                case Biome.FungalLair: return new Color(0.6f, 0.5f, 0.85f);
                case Biome.EmberLair: return new Color(1f, 0.45f, 0.4f);
                default: return new Color(0.85f, 0.8f, 0.9f);
            }
        }

        private ParticleSystem CreateMotes(Transform cam)
        {
            var go = new GameObject("AmbientMotes");
            go.transform.SetParent(cam, false);
            go.transform.localPosition = new Vector3(0f, 0f, 9f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 400;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4f, 8f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.11f);
            var emission = ps.emission;
            emission.rateOverTime = particlesPerSecond;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(30f, 18f, 1f);
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.35f;
            noise.frequency = 0.4f;
            var color = ps.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = Lighting.Unlit;
            renderer.sortingOrder = -10;
            ps.Play();
            return ps;
        }

        private void SetMotes(Biome biome)
        {
            var main = motes.main;
            var velocity = motes.velocityOverLifetime;
            velocity.enabled = true;
            switch (biome)
            {
                case Biome.Ember:
                case Biome.EmberLair:
                    main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.55f, 0.2f, 0.9f), new Color(1f, 0.85f, 0.4f, 0.9f));
                    velocity.y = new ParticleSystem.MinMaxCurve(0.6f, 1.6f);
                    break;
                case Biome.Fungal:
                case Biome.FungalLair:
                    main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.4f, 1f, 0.85f, 0.7f), new Color(0.7f, 0.6f, 1f, 0.7f));
                    velocity.y = new ParticleSystem.MinMaxCurve(-0.2f, 0.35f);
                    break;
                default:
                    main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.9f, 0.6f, 0.6f), new Color(0.9f, 0.9f, 1f, 0.5f));
                    velocity.y = new ParticleSystem.MinMaxCurve(-0.15f, 0.2f);
                    break;
            }
            velocity.x = new ParticleSystem.MinMaxCurve(-0.2f, 0.2f);
            velocity.z = new ParticleSystem.MinMaxCurve(0f, 0f);
        }
    }
}
