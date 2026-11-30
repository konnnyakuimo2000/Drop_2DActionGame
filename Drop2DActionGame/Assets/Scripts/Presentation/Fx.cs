using UnityEngine;

namespace Drop
{
    // 火花や破片などの粒の演出。シーンごとに粒のしくみを1つずつ作り、Emit で一度に出す
    public static class Fx
    {
        private static ParticleSystem sparks;
        private static ParticleSystem motes;

        // 重力で落ちる四角い粒(火花・破片・土ぼこり)
        public static void Burst(Vector3 position, Color color, int count, float speed, float size = 0.12f, float life = 0.5f, float upward = 0.4f)
        {
            var ps = Get(ref sparks, "FxSparks", 1.4f);
            if (ps == null) return;
            for (int i = 0; i < count; i++)
            {
                var dir = Random.insideUnitCircle.normalized;
                dir.y += upward;
                ps.Emit(new ParticleSystem.EmitParams
                {
                    position = position + (Vector3)(Random.insideUnitCircle * 0.15f),
                    velocity = dir.normalized * speed * Random.Range(0.4f, 1f),
                    startColor = Color.Lerp(color, Color.white, Random.Range(0f, 0.3f)),
                    startSize = size * Random.Range(0.6f, 1.2f),
                    startLifetime = life * Random.Range(0.6f, 1.1f),
                }, 1);
            }
        }

        // ふわっと上がって消える光の粒(拾ったとき・レベルアップ)
        public static void Glow(Vector3 position, Color color, int count, float spread = 0.6f, float size = 0.1f, float life = 0.9f)
        {
            var ps = Get(ref motes, "FxMotes", -0.15f);
            if (ps == null) return;
            for (int i = 0; i < count; i++)
            {
                ps.Emit(new ParticleSystem.EmitParams
                {
                    position = position + (Vector3)(Random.insideUnitCircle * spread),
                    velocity = new Vector3(Random.Range(-0.4f, 0.4f), Random.Range(0.6f, 1.8f), 0f),
                    startColor = color,
                    startSize = size * Random.Range(0.6f, 1.3f),
                    startLifetime = life * Random.Range(0.7f, 1.2f),
                }, 1);
            }
        }

        private static ParticleSystem Get(ref ParticleSystem ps, string name, float gravity)
        {
            if (!Application.isPlaying) return null;
            if (ps != null) return ps;
            var go = new GameObject(name);
            ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 3000;
            main.gravityModifier = gravity;
            main.startSpeed = 0f;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.1f));
            var color = ps.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = Lighting.Unlit;
            renderer.sortingOrder = 30;
            ps.Play();
            return ps;
        }
    }
}
