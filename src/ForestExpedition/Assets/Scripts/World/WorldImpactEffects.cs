using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ForestExpedition.World
{
    /// <summary>Bounded pools for stick splashes and small ballistic fragments.</summary>
    public sealed class WorldImpactEffects : MonoBehaviour
    {
        private sealed class Ripple
        {
            public LineRenderer Line;
            public float Age = 3;
            public float Delay;
        }

        private sealed class Fragment
        {
            public Transform Transform;
            public Vector3 Velocity;
            public Vector3 Spin;
            public float Age = 2;
            public float Lifetime;
            public float Size;
        }

        private readonly Ripple[] ripples = new Ripple[12];
        private readonly Fragment[] fragments = new Fragment[48];
        private MaterialPropertyBlock rippleProperties;
        private readonly System.Random random = new System.Random(9199);
        private ForestWorld world;
        private Material fragmentMaterial;
        private Mesh fragmentMesh;
        private AudioSource impactSound;
        private AudioClip groundClip;
        private AudioClip waterClip;
        private int rippleCursor;
        private int fragmentCursor;
        private bool initialized;

        public void Initialize(Material rippleMaterial, ForestWorld forest)
        {
            if (initialized) throw new InvalidOperationException("Impact effects have already been initialized.");
            if (rippleMaterial == null) throw new ArgumentNullException(nameof(rippleMaterial));
            if (forest == null) throw new ArgumentNullException(nameof(forest));
            world = forest;
            rippleProperties = new MaterialPropertyBlock();
            var circle = new Vector3[40];
            for (var i = 0; i < circle.Length; i++)
            {
                var angle = i * Mathf.PI * 2 / circle.Length;
                circle[i] = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            }
            for (var i = 0; i < ripples.Length; i++)
            {
                var node = new GameObject("Stick ripple");
                node.transform.SetParent(transform, false);
                var line = node.AddComponent<LineRenderer>();
                line.sharedMaterial = rippleMaterial;
                line.useWorldSpace = false;
                line.loop = true;
                line.positionCount = circle.Length;
                line.SetPositions(circle);
                line.widthMultiplier = 0.018f;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.enabled = false;
                ripples[i] = new Ripple { Line = line };
            }

            fragmentMesh = CreateFragmentMesh();
            var shader = Shader.Find("HDRP/Lit") ?? Shader.Find("Standard");
            fragmentMaterial = new Material(shader != null ? shader : rippleMaterial.shader) { name = "Forest fragments" };
            var color = new Color(0.2f, 0.12f, 0.06f);
            if (fragmentMaterial.HasProperty("_BaseColor")) fragmentMaterial.SetColor("_BaseColor", color);
            if (fragmentMaterial.HasProperty("_Color")) fragmentMaterial.SetColor("_Color", color);
            if (fragmentMaterial.HasProperty("_Smoothness")) fragmentMaterial.SetFloat("_Smoothness", 0.15f);
            for (var i = 0; i < fragments.Length; i++)
            {
                var node = new GameObject("Forest fragment");
                node.transform.SetParent(transform, false);
                node.AddComponent<MeshFilter>().sharedMesh = fragmentMesh;
                var renderer = node.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = fragmentMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                node.SetActive(false);
                fragments[i] = new Fragment { Transform = node.transform };
            }

            var soundNode = new GameObject("Stick contact sound");
            soundNode.transform.SetParent(transform, false);
            impactSound = soundNode.AddComponent<AudioSource>();
            impactSound.playOnAwake = false;
            impactSound.spatialBlend = 0.85f;
            impactSound.minDistance = 2;
            impactSound.maxDistance = 12;
            impactSound.dopplerLevel = 0;
            groundClip = CreateImpactClip(false);
            waterClip = CreateImpactClip(true);
            initialized = true;
        }

        public void PlayImpact(Vector3 point, Vector3 normal)
        {
            if (!initialized) return;
            var water = point.y < WorldSampler.WaterLevel + 0.25f && world.HeightAt(point) < WorldSampler.WaterLevel;
            impactSound.transform.position = point;
            impactSound.pitch = 0.9f + NextFloat() * 0.2f;
            impactSound.PlayOneShot(water ? waterClip : groundClip, water ? 0.37f : 0.3f);
            if (water)
            {
                point.y = WorldSampler.WaterLevel + 0.035f;
                for (var i = 0; i < 2; i++)
                {
                    var ripple = ripples[rippleCursor++ % ripples.Length];
                    ripple.Age = 0;
                    ripple.Delay = i * 0.2f;
                    ripple.Line.transform.position = point + Vector3.up * (i * 0.003f);
                }
                return;
            }

            var surfaceNormal = normal.sqrMagnitude > 0.01f ? normal.normalized : Vector3.up;
            for (var i = 0; i < 8; i++)
            {
                var fragment = fragments[fragmentCursor++ % fragments.Length];
                fragment.Transform.gameObject.SetActive(true);
                fragment.Transform.position = point + surfaceNormal * 0.04f;
                fragment.Transform.rotation = Quaternion.Euler(NextFloat() * 360, NextFloat() * 360, NextFloat() * 360);
                fragment.Velocity = surfaceNormal * (0.7f + NextFloat() * 1.2f)
                    + new Vector3(NextFloat() - 0.5f, NextFloat() * 0.4f, NextFloat() - 0.5f) * 1.4f;
                fragment.Spin = new Vector3(NextFloat(), NextFloat(), NextFloat()) * 490;
                fragment.Age = 0;
                fragment.Lifetime = 0.35f + NextFloat() * 0.3f;
                fragment.Size = 0.018f + NextFloat() * 0.024f;
                fragment.Transform.localScale = Vector3.one * fragment.Size;
            }
        }

        public void PlayFootstep(Vector3 point, bool inWater)
        {
            if (!inWater || !initialized) return;
            point.y = WorldSampler.WaterLevel + 0.035f;
            var ripple = ripples[rippleCursor++ % ripples.Length];
            ripple.Age = 0;
            ripple.Delay = 0;
            ripple.Line.transform.position = point;
        }

        private void Update()
        {
            if (!initialized) return;
            var deltaTime = Mathf.Min(Time.deltaTime, 0.05f);
            foreach (var ripple in ripples)
            {
                if (ripple.Age > 2) continue;
                ripple.Age += deltaTime;
                var age = ripple.Age - ripple.Delay;
                var visible = age >= 0 && age < 1.6f;
                ripple.Line.enabled = visible;
                if (!visible) continue;
                var life = 1 - age / 1.6f;
                ripple.Line.transform.localScale = Vector3.one * (0.065f + age * 0.68f);
                ripple.Line.widthMultiplier = 0.015f * life;
                var color = new Color(0.73f, 0.84f, 0.77f, life * 0.5f);
                ripple.Line.startColor = color;
                ripple.Line.endColor = color;
                rippleProperties.SetColor("_UnlitColor", color);
                rippleProperties.SetColor("_BaseColor", color);
                ripple.Line.SetPropertyBlock(rippleProperties);
            }
            foreach (var fragment in fragments)
            {
                if (!fragment.Transform.gameObject.activeSelf) continue;
                fragment.Age += deltaTime;
                if (fragment.Age >= fragment.Lifetime)
                {
                    fragment.Transform.gameObject.SetActive(false);
                    continue;
                }
                fragment.Velocity += Vector3.down * (9.8f * deltaTime);
                fragment.Transform.position += fragment.Velocity * deltaTime;
                fragment.Transform.Rotate(fragment.Spin * deltaTime, Space.Self);
                var fade = Mathf.Clamp01((fragment.Lifetime - fragment.Age) / 0.16f);
                fragment.Transform.localScale = Vector3.one * (fragment.Size * fade);
            }
        }

        public void ShiftOrigin(Vector3 shift)
        {
            if (!initialized) return;
            foreach (var ripple in ripples) ripple.Line.transform.position -= shift;
            foreach (var fragment in fragments) fragment.Transform.position -= shift;
            impactSound.transform.position -= shift;
        }

        private float NextFloat() => (float)random.NextDouble();

        private static Mesh CreateFragmentMesh()
        {
            var mesh = new Mesh { name = "Small bark fragment" };
            mesh.vertices = new[] { new Vector3(-0.4f, 0, -0.2f), new Vector3(0.6f, 0, -0.1f), new Vector3(0, 0, 0.35f), new Vector3(0, 0.28f, 0) };
            mesh.triangles = new[] { 0, 2, 1, 0, 1, 3, 1, 2, 3, 2, 0, 3 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static AudioClip CreateImpactClip(bool water)
        {
            const int sampleRate = 24000;
            var samples = new float[water ? sampleRate / 3 : sampleRate / 6];
            var random = new System.Random(water ? 809 : 73);
            var filtered = 0f;
            for (var i = 0; i < samples.Length; i++)
            {
                var time = (float)i / sampleRate;
                var noise = (float)(random.NextDouble() * 2 - 1);
                filtered = Mathf.Lerp(filtered, noise, water ? 0.16f : 0.65f);
                var envelope = Mathf.Min(time * 500, 1) * Mathf.Exp(-time * (water ? 14 : 36));
                var tone = Mathf.Sin(time * 2 * Mathf.PI * (water ? 320 - time * 480 : 185));
                samples[i] = (filtered * 0.7f + tone * (water ? 0.1f : 0.23f)) * envelope;
            }
            var clip = AudioClip.Create(water ? "Stick water tap" : "Stick wood tap", samples.Length, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private void OnDestroy()
        {
            foreach (var ripple in ripples) if (ripple?.Line != null) Destroy(ripple.Line.gameObject);
            foreach (var fragment in fragments) if (fragment?.Transform != null) Destroy(fragment.Transform.gameObject);
            if (impactSound != null)
            {
                impactSound.Stop();
                Destroy(impactSound.gameObject);
            }
            if (groundClip != null) Destroy(groundClip);
            if (waterClip != null) Destroy(waterClip);
            if (fragmentMaterial != null) Destroy(fragmentMaterial);
            if (fragmentMesh != null) Destroy(fragmentMesh);
        }
    }
}
