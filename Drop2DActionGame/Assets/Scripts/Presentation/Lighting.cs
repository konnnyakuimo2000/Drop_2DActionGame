using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Drop
{
    // 2D ライトと、光る見た目のための部品
    public static class Lighting
    {
        private static Material unlit;

        // 光の影響を受けない(暗い場所でも明るく見える)スプライト用のマテリアル
        public static Material Unlit
        {
            get
            {
                if (unlit != null) return unlit;
                var shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default") ?? Shader.Find("Sprites/Default");
                unlit = new Material(shader) { name = "RuntimeSpriteUnlit", hideFlags = HideFlags.DontSave };
                return unlit;
            }
        }

        // 点光源を作る。実行時に作った光は、どのソートレイヤーにも当たるようにする
        public static Light2D PointLight(Transform parent, Vector3 localPosition, Color color, float intensity, float radius, float innerRadius = 0f)
        {
            var go = new GameObject("Light");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            var light = go.AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.pointLightOuterRadius = radius;
            light.pointLightInnerRadius = innerRadius;
            light.falloffIntensity = 0.6f;
            light.shadowsEnabled = false;
            if (light.targetSortingLayers == null || light.targetSortingLayers.Length == 0)
            {
                var layers = SortingLayer.layers;
                var ids = new int[layers.Length];
                for (int i = 0; i < layers.Length; i++) ids[i] = layers[i].id;
                light.targetSortingLayers = ids;
            }
            return light;
        }

        // 単色の 1 ピクセルのスプライト(UI の帯や、四角い粒に使う)
        private static Sprite white;

        public static Sprite WhitePixel
        {
            get
            {
                if (white != null) return white;
                var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, hideFlags = HideFlags.DontSave };
                tex.SetPixel(0, 0, Color.white);
                tex.Apply();
                white = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
                white.hideFlags = HideFlags.DontSave;
                return white;
            }
        }
    }
}
