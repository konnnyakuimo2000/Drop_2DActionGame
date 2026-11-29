using UnityEngine;
using Drop;

public class PlayerDeathEffect : MonoBehaviour
{
    [Header("爆散設定")]
    [SerializeField] private int columns = 5;
    [SerializeField] private int rows = 7;
    [SerializeField] private float force = 5f;
    [SerializeField] private float gravity = 1f;
    [SerializeField] private float destroyTime = 3f;

    private Stats stats;
    private SpriteRenderer[] renderers;
    private Rigidbody2D rb;
    private PlayerController playerController;
    private bool isDead;

    private void Awake()
    {
        stats = GetComponent<Stats>();
        renderers = GetComponentsInChildren<SpriteRenderer>();
        rb = GetComponent<Rigidbody2D>();
        playerController = GetComponent<PlayerController>();
    }

    private void OnEnable()
    {
        if (stats != null)
            stats.OnDied += HandleDeath;
    }

    private void OnDisable()
    {
        if (stats != null)
            stats.OnDied -= HandleDeath;
    }

    private void HandleDeath()
    {
        if (isDead) return;
        isDead = true;

        // プレイヤーの操作と物理演算を停止
        if (playerController != null)
            playerController.enabled = false;

        if (rb != null)
            rb.simulated = false;

        // 各Spriteを破片にする
        foreach (SpriteRenderer source in renderers)
        {
            if (source == null || !source.enabled)
                continue;

            CreateFragments(source);

            // 元のSpriteを非表示にする
            source.enabled = false;
        }

        // 当たり判定を無効化
        foreach (Collider2D col in
                 GetComponentsInChildren<Collider2D>())
        {
            col.enabled = false;
        }

        // 一定時間後に本体を削除
        Destroy(gameObject, destroyTime);
    }

    private void CreateFragments(SpriteRenderer source)
    {
        Sprite originalSprite = source.sprite;

        if (originalSprite == null)
            return;

        Texture2D originalTexture = originalSprite.texture;

        // Spriteの画像を読み取れるか確認
        bool canRead = originalTexture.isReadable;

        Rect textureRect = originalSprite.textureRect;

        int textureX = Mathf.RoundToInt(textureRect.x);
        int textureY = Mathf.RoundToInt(textureRect.y);
        int textureWidth = Mathf.RoundToInt(textureRect.width);
        int textureHeight = Mathf.RoundToInt(textureRect.height);

        Bounds bounds = source.bounds;

        float width = bounds.size.x / columns;
        float height = bounds.size.y / rows;

        for (int x = 0; x < columns; x++)
        {
            for (int y = 0; y < rows; y++)
            {
                int px0 = x * textureWidth / columns;
                int px1 = (x + 1) * textureWidth / columns;

                int py0 = y * textureHeight / rows;
                int py1 = (y + 1) * textureHeight / rows;

                int pieceWidth = px1 - px0;
                int pieceHeight = py1 - py0;

                if (pieceWidth <= 0 || pieceHeight <= 0)
                    continue;

                Vector3 position = new Vector3(
                    bounds.min.x + width * (x + 0.5f),
                    bounds.min.y + height * (y + 0.5f),
                    bounds.center.z
                );

                GameObject fragment =
                    new GameObject("DeathFragment");

                fragment.transform.position = position;
                fragment.transform.rotation =
                    source.transform.rotation;
                fragment.transform.localScale =
                    source.transform.lossyScale;

                SpriteRenderer sr =
                    fragment.AddComponent<SpriteRenderer>();

                sr.color = Color.blue;
                sr.sortingLayerID = source.sortingLayerID;
                sr.sortingOrder = source.sortingOrder + 1;

                if (canRead)
                {
                    // 元のSpriteから該当部分の画像を切り出す
                    Color[] pixels = originalTexture.GetPixels(
                        textureX + px0,
                        textureY + py0,
                        pieceWidth,
                        pieceHeight
                    );

                    Texture2D pieceTexture =
                        new Texture2D(pieceWidth, pieceHeight);

                    pieceTexture.SetPixels(pixels);
                    pieceTexture.Apply();

                    Sprite pieceSprite = Sprite.Create(
                        pieceTexture,
                        new Rect(0, 0, pieceWidth, pieceHeight),
                        new Vector2(0.5f, 0.5f),
                        originalSprite.pixelsPerUnit
                    );

                    sr.sprite = pieceSprite;

                    // 破片と一緒に画像も削除
                    Destroy(pieceSprite, destroyTime);
                    Destroy(pieceTexture, destroyTime);
                }
                else
                {
                    // 読み取れない場合は色付きの四角形にする
                    sr.sprite = Sprite.Create(
                        Texture2D.whiteTexture,
                        new Rect(0, 0, 1, 1),
                        new Vector2(0.5f, 0.5f)
                    );

                    fragment.transform.localScale =
                        new Vector3(width, height, 1f);
                }

                Rigidbody2D fragmentRb =
                    fragment.AddComponent<Rigidbody2D>();

                fragmentRb.gravityScale = gravity;

                Vector2 direction =
                    (Vector2)(position - bounds.center);

                direction += Random.insideUnitCircle * 0.5f;
                direction.y += 0.5f;
                direction.Normalize();

                fragmentRb.AddForce(
                    direction * force *
                    Random.Range(0.7f, 1.3f),
                    ForceMode2D.Impulse
                );

                fragmentRb.AddTorque(
                    Random.Range(-180f, 180f),
                    ForceMode2D.Impulse
                );

                Destroy(fragment, destroyTime);
            }
        }
    }
}
