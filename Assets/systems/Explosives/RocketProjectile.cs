using UnityEngine;

/// <summary>
/// An RPG rocket: flies straight (no drop) trailing smoke and explodes on whatever it hits, or when its lifetime runs
/// out. The blast (see <see cref="Explosion"/>) hurts and knocks back everything around it, sets off dynamite, and
/// throws the player away from it: fire at your feet to blast up (a rocket jump), at a wall to be thrown off it.
/// The blast's damage is the weapon's (with the player's damage boost), set by <see cref="Projectile"/>.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public sealed class RocketProjectile : MonoBehaviour
{
    public BlastSettings blast = new BlastSettings
    {
        radius = 4.5f, damage = 150f, edgeDamage = 25f, playerShare = .1f, throughCover = .35f,
        force = 10f, knockback = 15f, knockUp = .4f, playerKnockback = 2f, playerLaunch = 16f, launchFullWithin = 2.6f, launchLift = .8f,
    };
    [Tooltip("Seconds before it blows up in the air if it hits nothing.")]
    [Min(.5f)] public float lifetime = 6f;

    [Header("Effects")]
    public GameObject explosionFx;
    public SoundEffect explosionSound = new SoundEffect();
    [Tooltip("Smoke trail: left behind to fade out when the rocket explodes.")]
    public ParticleSystem trail;
    [Tooltip("The rocket motor's roar (loops in flight).")]
    public AudioSource motor;

    private Projectile projectile;
    private Rigidbody body;
    private GameObject owner;
    private float explodeAt;
    private bool exploded;

    private void Awake()
    {
        projectile = GetComponent<Projectile>();
        body = GetComponent<Rigidbody>();
    }

    private void Start()
    {
        explodeAt = Time.time + lifetime;
        var player = FindAnyObjectByType<Player>(); // only the player fires rockets
        if (player != null) owner = player.gameObject;
        if (motor != null) { SettingsManager.Route(motor, AudioChannel.SFX); motor.Play(); }
    }

    private void Update()
    {
        if (Time.time >= explodeAt) Explode(transform.position);
        else if (body != null && body.linearVelocity.sqrMagnitude > 1f) transform.rotation = Quaternion.LookRotation(body.linearVelocity);
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (collision.collider.isTrigger) return;
        // just short of the surface, so the blast isn't buried in it
        Vector3 at = collision.contactCount > 0 ? collision.GetContact(0).point + collision.GetContact(0).normal * .15f : transform.position;
        Explode(at);
    }

    private void Explode(Vector3 at)
    {
        if (exploded) return;
        exploded = true;
        if (projectile != null && projectile.damage > 0f && blast.damage > 0f)
        {
            // the weapon's damage (and the player's damage boost) sets the blast's strength
            float scale = projectile.damage / blast.damage;
            blast.damage *= scale;
            blast.edgeDamage *= scale;
        }
        if (explosionFx != null) Destroy(Instantiate(explosionFx, at, Quaternion.identity), 5f);
        Explosion.PlayBang(at, explosionSound, "Rocket Bang");
        Explosion.Detonate(at, blast, owner, transform);

        if (trail != null)
        {
            // let the smoke already in the air hang there and fade
            trail.transform.SetParent(null, true);
            trail.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            Destroy(trail.gameObject, trail.main.startLifetime.constantMax + .5f);
        }
        Destroy(gameObject);
    }
}
