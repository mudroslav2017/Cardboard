using UnityEngine;

namespace Cardboard
{
    [RequireComponent(typeof(FactoryPhysicsProp))]
    internal sealed class FactoryPaperPlane : MonoBehaviour
    {
        enum Flight { None, Thrown, Airflow }

        internal FactoryPaperFold Fold { private get; set; }
        FactoryPhysicsProp prop;
        Vector3 heading;
        Flight flight;
        float launchHeight, nextLandingCheck, takeoffAt, lastAirflowAt = float.NegativeInfinity;

        void Awake()
        {
            prop = GetComponent<FactoryPhysicsProp>();
            launchHeight = transform.position.y;
        }

        internal void Release(bool thrown)
        {
            flight = thrown ? Flight.Thrown : Flight.None;
            if (!thrown) return;
            nextLandingCheck = 0f;
            var body = prop.Body;
            launchHeight = body.position.y;
            heading = body.linearVelocity.normalized;
            body.angularVelocity = Vector3.zero;
            body.rotation = Quaternion.LookRotation(heading, Vector3.up);
        }

        internal void ReceiveAirflow(Vector3 direction, float strength)
        {
            if (prop.IsHeld || prop.Body.isKinematic || strength < .1f) return;
            var forward = Vector3.ProjectOnPlane(direction, Vector3.up);
            if (forward.sqrMagnitude < .001f) return;
            forward.Normalize();
            var body = prop.Body;
            float now = Time.fixedTime;
            bool newBlast = now - lastAirflowAt > .22f;
            lastAirflowAt = now;
            float cruise = Mathf.Lerp(2.35f, 3.35f, strength);
            if (flight == Flight.None && newBlast)
            {
                flight = Flight.Airflow;
                heading = forward;
                takeoffAt = now;
                launchHeight = body.position.y;
                body.angularVelocity = Vector3.zero;
                body.AddForce(forward * cruise + Vector3.up * Mathf.Lerp(1.05f, 1.48f, strength) - body.linearVelocity,
                    ForceMode.VelocityChange);
            }
            else if (flight == Flight.Airflow)
            {
                heading = Vector3.RotateTowards(heading, forward, 4f * Time.fixedDeltaTime, 0f);
                float acceleration = Mathf.Clamp((cruise - Vector3.Dot(body.linearVelocity, forward)) * 4f, 0f, 3f);
                body.AddForce(forward * acceleration * strength, ForceMode.Acceleration);
            }
            else if (flight == Flight.Thrown)
                body.AddForce((forward + Vector3.up * .16f) * (2.1f * strength), ForceMode.Acceleration);
        }

        void FixedUpdate()
        {
            if (prop.IsHeld) return;
            var body = prop.Body;
            if (body.position.y < launchHeight - 14f)
            {
                Fold.RecoverFromFall();
                return;
            }
            if (flight == Flight.None) return;
            if (body.IsSleeping())
            {
                if (flight == Flight.Airflow) flight = Flight.None;
                else
                {
                    var planeBounds = prop.GetComponent<Collider>().bounds;
                    TryLand(new Vector3(planeBounds.center.x, planeBounds.min.y, planeBounds.center.z));
                }
                return;
            }

            var velocity = body.linearVelocity;
            Vector3 level = Vector3.ProjectOnPlane(heading, Vector3.up).normalized;
            float speed = Mathf.Max(0, Vector3.Dot(velocity, level));
            // Lift drops with airspeed and never cancels gravity completely.
            float lift = flight == Flight.Airflow
                ? .73f * Mathf.InverseLerp(1.1f, 2.95f, speed)
                : .84f * Mathf.InverseLerp(2f, 9.5f, speed);
            body.AddForce(-Physics.gravity * lift - velocity * .26f, ForceMode.Acceleration);
            if (velocity.sqrMagnitude < .04f) return;
            var attitudeDirection = velocity;
            if (flight == Flight.Airflow) attitudeDirection.y = Mathf.Clamp(velocity.y, -.35f, .42f);
            var attitude = Quaternion.LookRotation(attitudeDirection, Vector3.up);
            attitude *= Quaternion.Euler(0, 0, Mathf.Sin(Time.time * 7f) * 5f);
            body.MoveRotation(Quaternion.RotateTowards(body.rotation, attitude, 260f * Time.fixedDeltaTime));
        }

        void OnCollisionEnter(Collision collision) => CheckLanding(collision);
        void OnCollisionStay(Collision collision) => CheckLanding(collision);

        void CheckLanding(Collision collision)
        {
            if (flight == Flight.None || prop.IsHeld) return;
            for (int i = 0; i < collision.contactCount; i++)
            {
                var contact = collision.GetContact(i);
                if (contact.normal.y < .56f) continue;
                if (flight == Flight.Thrown) TryLand(contact.point);
                else if (Time.fixedTime - takeoffAt > .16f && prop.Body.linearVelocity.y <= .12f) flight = Flight.None;
                return;
            }
        }

        void TryLand(Vector3 point)
        {
            if (Time.time < nextLandingCheck) return;
            nextLandingCheck = Time.time + .16f;
            if (Fold.TryLand(point)) flight = Flight.None;
        }
    }
}
