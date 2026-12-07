using UnityEngine;
using Object = UnityEngine.Object;

namespace Cardboard
{
    internal sealed class FactoryRatPour
    {
        const float FirstRelease = .68f, ReleaseInterval = .062f, FlightTime = .37f;
        internal const float LastLanding = FirstRelease + (FactoryRatHunt.Quota - 1) * ReleaseInterval + FlightTime;
        internal const float EndTime = LastLanding + .32f;

        readonly FactoryKitchen kitchen;
        readonly FactoryRatPickupMotion pickupMotion;
        readonly Transform basketSource;
        Transform basket;
        Transform[] rats;
        Pose[] slots;
        float[] sizes;

        internal FactoryRatPour(FactoryKitchen kitchen, FactoryRatPickupMotion pickupMotion, Transform basketSource)
        {
            this.kitchen = kitchen;
            this.pickupMotion = pickupMotion;
            this.basketSource = basketSource;
        }

        internal Transform Basket => basket;
        internal Transform Rat(int index) => rats[index];

        internal void Present(FactoryCoopRatPour pour, float time)
        {
            if (!basket) MakeBasket();
            var source = new Pose(pour.Source.Position, pour.Source.Rotation);
            var crate = kitchen.RatCrate;
            Vector3 direction = Vector3.ProjectOnPlane(crate.position - source.position, Vector3.up);
            Quaternion approach = Quaternion.LookRotation(direction.sqrMagnitude > .001f ? direction : crate.forward);
            Vector3 mouth = crate.position + approach * new Vector3(-.12f, .43f, -.06f);
            var tipped = new Pose(mouth - approach * new Vector3(.06f, -.15f, -.06f),
                approach * Quaternion.Euler(110, 0, -17));
            Pose basketPose = At(source, tipped, time);
            basket.SetPositionAndRotation(basketPose.position, basketPose.rotation);

            int landed = 0;
            for (int i = 0; i < rats.Length; i++)
            {
                float release = FirstRelease + i * ReleaseInterval;
                float flight = time - release;
                var rat = rats[i];
                if (flight >= FlightTime)
                {
                    rat.gameObject.SetActive(false);
                    landed++;
                    continue;
                }

                rat.gameObject.SetActive(true);
                var slot = slots[i];
                var lip = new Vector3((i % 5 - 2) * .028f, .015f, .164f);
                if (flight < 0)
                {
                    float slide = Mathf.InverseLerp(release - .21f, release, time);
                    rat.localScale = Vector3.one * sizes[i];
                    rat.SetLocalPositionAndRotation(Vector3.Lerp(slot.position, lip, slide * slide),
                        Quaternion.Slerp(slot.rotation, Quaternion.Euler(0, (i % 2) * 180, 0), slide));
                    continue;
                }

                // Solve a gravity-driven fall into the matching crate slot.
                Pose releasePose = At(source, tipped, release);
                Vector3 start = releasePose.position + releasePose.rotation * lip;
                Quaternion rotation = releasePose.rotation * Quaternion.Euler(0, (i % 2) * 180, 0);
                Transform model = rat.GetChild(0);
                Transform resting = kitchen.CrateRat(i);
                Quaternion endRotation = resting.rotation * Quaternion.Inverse(model.localRotation);
                float endSize = resting.lossyScale.x / model.localScale.x;
                Vector3 end = resting.position - endRotation * model.localPosition * endSize;
                Vector3 gravity = Physics.gravity;
                Vector3 launch = (end - start - gravity * (.5f * FlightTime * FlightTime)) / FlightTime;
                float blend = flight / FlightTime;
                rat.localScale = Vector3.one * Mathf.Lerp(sizes[i], endSize, blend);
                Quaternion spin = Quaternion.AngleAxis(Mathf.Sin(blend * Mathf.PI) * (i % 2 == 0 ? 56 : -56),
                    releasePose.rotation * Vector3.right);
                rat.SetPositionAndRotation(start + launch * flight + .5f * gravity * flight * flight,
                    spin * Quaternion.Slerp(rotation, endRotation, blend));
            }
            kitchen.ShowCrateRats(kitchen.RatStock + landed);
        }

        internal void Clear()
        {
            if (basket)
            {
                basket.gameObject.SetActive(false);
                if (Application.isPlaying) Object.Destroy(basket.gameObject);
                else Object.DestroyImmediate(basket.gameObject);
            }
            basket = null;
        }

        void MakeBasket()
        {
            pickupMotion.ShowContents(FactoryRatHunt.Quota);
            basket = Object.Instantiate(basketSource.gameObject).transform;
            basket.name = "Pouring basket";
            basket.gameObject.SetActive(true);
            rats = new Transform[FactoryRatHunt.Quota];
            slots = new Pose[rats.Length];
            sizes = new float[rats.Length];
            for (int i = 0; i < rats.Length; i++)
            {
                var rat = basket.GetChild(pickupMotion.BasketRats[i].transform.GetSiblingIndex());
                rats[i] = rat;
                slots[i] = new Pose(rat.localPosition, rat.localRotation);
                sizes[i] = rat.localScale.x;
            }
        }

        static Pose At(Pose source, Pose tipped, float time)
        {
            float extend = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, FirstRelease - .12f, time));
            float lower = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(LastLanding, EndTime, time));
            Vector3 lowered = source.position - Vector3.up * .86f;
            return new Pose(Vector3.Lerp(Vector3.Lerp(source.position, tipped.position, extend), lowered, lower),
                Quaternion.Slerp(Quaternion.Slerp(source.rotation, tipped.rotation, extend), source.rotation, lower));
        }
    }
}
