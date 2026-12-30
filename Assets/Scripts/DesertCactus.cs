using UnityEngine;

[DisallowMultipleComponent]
public sealed class DesertCactus : MonoBehaviour
{
    [SerializeField, Min(0f)] private float damage = 2f;

    // The trunk, arms and car can generate several contacts in a single impact.
    private float lastFootContact = float.NegativeInfinity;
    private float lastCarHit = float.NegativeInfinity;
    private float lastEnemyHit = float.NegativeInfinity;
    private HordeEnemy lastEnemy;

    public void Touch(PlayerHealth player)
    {
        if (!player.AliveOnFoot) return;
        if (Time.time - lastFootContact > .3f) player.TakeDamage(damage);
        lastFootContact = Time.time;
    }

    private void OnCollisionEnter(Collision collision)
    {
        var body = collision.rigidbody;
        if (body == null) return;

        if (body.TryGetComponent(out CarController car))
        {
            if (Time.time - lastCarHit < .6f) return;
            lastCarHit = Time.time;
            car.TakeVehicleDamage(damage, null, transform.position);
        }
        else if (body.TryGetComponent(out HordeEnemy enemy) && enemy.IsKnockedBack)
        {
            if (enemy == lastEnemy && Time.time - lastEnemyHit < .3f) return;
            lastEnemy = enemy;
            lastEnemyHit = Time.time;
            enemy.TakeDamage(damage, 0);
        }
    }
}
