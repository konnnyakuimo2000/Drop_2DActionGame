using UnityEngine;

public class JumpPad : MonoBehaviour
{
    public float jumpForce = 15f;

    [SerializeField]
    private ParticleSystem jumpBurst;

    private void OnTriggerEnter2D(Collider2D other)
    {
        Rigidbody2D rb = other.attachedRigidbody;

        if (rb != null &&
            rb.gameObject.layer == LayerMask.NameToLayer("Player"))
        {
            rb.linearVelocity = new Vector2(
                rb.linearVelocity.x,
                jumpForce
            );

            if (jumpBurst != null)
            {
                jumpBurst.Stop(true,
                    ParticleSystemStopBehavior.StopEmittingAndClear);
                jumpBurst.Play();
            }
        }
    }
}