using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Drop
{
    // 敵の強さを確かめるテスト用ステージ。敵 1 種類ごとに閉じた部屋を作り、キーで部屋を移動する
    //  数字キー 1〜9,0 / Tab(次の部屋)/ Shift+Tab(前の部屋): 部屋へ移動(体力全回復、敵を出し直す)
    //  F: 今の部屋の敵を出し直す / H: 体力全回復 / G: 無敵(練習用)の切り替え
    // 最後の部屋は全種類の敵を同時に出す
    public class Enemy_TestStage : MonoBehaviour
    {
        [SerializeField] private GameObject playerPrefab;
        [SerializeField] private GameObject hudPrefab;
        [SerializeField] private GameObject[] enemies;
        [SerializeField] private float roomWidth = 36f;
        [SerializeField] private float roomSpacing = 44f;

        private static Sprite square;
        private readonly List<GameObject> spawned = new List<GameObject>();
        private PlayerController player;
        private int room;
        private bool god;

        private int RoomCount => enemies.Length + 1; // 最後は全種類

        private void Awake()
        {
            if (hudPrefab != null) Instantiate(hudPrefab);
            var go = Instantiate(playerPrefab);
            player = go.GetComponent<PlayerController>();
            for (int i = 0; i < RoomCount; i++) BuildRoom(i);
        }

        private void Start() => Enter(0);

        private static Sprite Square()
        {
            if (square == null)
            {
                var tex = new Texture2D(1, 1);
                tex.SetPixel(0, 0, Color.white);
                tex.Apply();
                square = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
            }
            return square;
        }

        private Vector2 RoomCenter(int i) => new Vector2(i * roomSpacing, 0f);

        private void Block(string name, Vector2 center, Vector2 size, Color color)
        {
            var go = new GameObject(name) { layer = Mathf.Max(0, LayerMask.NameToLayer("Ground")) };
            go.transform.SetParent(transform, false);
            go.transform.position = center;
            go.transform.localScale = size;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = Square();
            sr.color = color;
            go.AddComponent<BoxCollider2D>().size = Vector2.one;
        }

        private void BuildRoom(int i)
        {
            Vector2 c = RoomCenter(i);
            Block("Floor", c + new Vector2(0f, -0.5f), new Vector2(roomWidth + 2f, 1f), new Color(0.35f, 0.35f, 0.4f));
            Block("WallL", c + new Vector2(-roomWidth / 2f - 0.5f, 8f), new Vector2(1f, 18f), new Color(0.25f, 0.25f, 0.3f));
            Block("WallR", c + new Vector2(roomWidth / 2f + 0.5f, 8f), new Vector2(1f, 18f), new Color(0.25f, 0.25f, 0.3f));
            Block("Ceiling", c + new Vector2(0f, 17.5f), new Vector2(roomWidth + 2f, 1f), new Color(0.25f, 0.25f, 0.3f));
            // 空中戦の足場
            Block("PlatformL", c + new Vector2(-9f, 4f), new Vector2(6f, 0.5f), new Color(0.45f, 0.45f, 0.5f));
            Block("PlatformR", c + new Vector2(9f, 4f), new Vector2(6f, 0.5f), new Color(0.45f, 0.45f, 0.5f));
        }

        private string RoomName(int i) => i < enemies.Length ? enemies[i].name : "All";

        private void Enter(int i)
        {
            room = (i % RoomCount + RoomCount) % RoomCount;
            Vector2 c = RoomCenter(room);
            player.Respawn(new Vector3(c.x - roomWidth / 2f + 4f, 2f, 0f));
            player.Stats.Heal(100f);
            Spawn();
        }

        private void Spawn()
        {
            foreach (var e in spawned) if (e != null) Destroy(e);
            spawned.Clear();
            foreach (var h in FindObjectsByType<Enemy_Hazard>(FindObjectsSortMode.None)) Destroy(h.gameObject);

            Vector2 c = RoomCenter(room);
            if (room < enemies.Length) spawned.Add(Instantiate(enemies[room], new Vector3(c.x + 8f, 2f, 0f), Quaternion.identity));
            else
                for (int i = 0; i < enemies.Length; i++)
                    spawned.Add(Instantiate(enemies[i], new Vector3(c.x - 14f + i * 28f / enemies.Length + 10f, 2f, 0f), Quaternion.identity));
        }

        private void Update()
        {
            var k = Keyboard.current;
            if (k == null) return;
            if (k.tabKey.wasPressedThisFrame) Enter(room + (k.shiftKey.isPressed ? -1 : 1));
            Key[] digits = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9, Key.Digit0 };
            for (int i = 0; i < digits.Length && i < RoomCount; i++)
                if (k[digits[i]].wasPressedThisFrame) Enter(i);
            if (k.fKey.wasPressedThisFrame) Spawn();
            if (k.hKey.wasPressedThisFrame) player.Stats.Heal(100f);
            if (k.gKey.wasPressedThisFrame) god = !god;
            player.Stats.KeepInvincible = god;
        }

        private void OnGUI()
        {
            var style = new GUIStyle(GUI.skin.label) { fontSize = 16 };
            GUI.Label(new Rect(10, 50, 700, 30), $"部屋 {room + 1}/{RoomCount}: {RoomName(room)}" + (god ? "  [無敵]" : ""), style);
            GUI.Label(new Rect(10, 75, 700, 30), "1-9,0/Tab: 部屋移動  F: 敵を出し直す  H: 回復  G: 無敵", style);
        }
    }
}
