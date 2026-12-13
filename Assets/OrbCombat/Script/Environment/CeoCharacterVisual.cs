using System.Collections.Generic;
using UnityEngine;

namespace OrbCombat
{
    [DefaultExecutionOrder(500)]
    public sealed class CeoCharacterVisual : MonoBehaviour
    {
        private readonly List<Object> resources = new List<Object>();
        private CeoBoss boss;
        private Dictionary<string, ModelPart> modelParts;
        private readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();

        [System.Serializable]
        private sealed class ModelPart
        {
            public string name;
            public Vector3 offset;
            public Vector3[] vertices;
            public int[] triangles;
        }

        [System.Serializable]
        private sealed class BodyAsset
        {
            public ModelPart[] parts;
        }
        private Transform originalModel, body, head;
        private Transform leftHip, rightHip, leftKnee, rightKnee, leftShoe, rightShoe;
        private Transform leftArm, rightArm, originalLeftArm, originalRightArm, originalLeftElbow, originalRightElbow;
        private Vector3 previousPosition;
        private float walkPhase, walkWeight, filteredSpeed;
        private ParticleSystem footDust;
        private const float StrideLength = .86f;
        private const float StanceFraction = .55f;
        private const float UpperLegLength = .39f;
        private const float LowerLegLength = .43f;
        private const float AnkleHeight = .165f;

        private void Awake()
        {
            boss = GetComponent<CeoBoss>();
            TextAsset asset = Resources.Load<TextAsset>("OrbCombat_CEO_Body");
            if (!asset) return;

            modelParts = new Dictionary<string, ModelPart>();
            foreach (ModelPart part in JsonUtility.FromJson<BodyAsset>(asset.text).parts)
                modelParts.Add(part.name, part);
        }

        private bool Build()
        {
            head = boss.head;
            originalModel = transform.Find("CEO character");
            if (modelParts == null || !head || !originalModel || head.parent != originalModel) return false;

            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (!shader) return false;

            foreach (Transform bone in originalModel.GetComponentsInChildren<Transform>(true))
            {
                switch (bone.name)
                {
                    case "Shoulder_L": originalLeftArm = bone; break;
                    case "Shoulder_R": originalRightArm = bone; break;
                    case "Elbow_L": originalLeftElbow = bone; break;
                    case "Elbow_R": originalRightElbow = bone; break;
                }
            }

            foreach (Renderer renderer in originalModel.GetComponentsInChildren<Renderer>(true))
                if (renderer.transform != head && !renderer.transform.IsChildOf(head)) renderer.enabled = false;

            Material jacket = Cloth(shader, new Color(.115f, .152f, .217f), .22f);
            Material lapel = Cloth(shader, new Color(.164f, .208f, .280f), .26f);
            Material shirt = Cloth(shader, new Color(.88f, .84f, .73f), .19f);
            Material seam = Cloth(shader, new Color(.75f, .69f, .57f), .12f);
            Material collar = Cloth(shader, new Color(.99f, .95f, .84f), .19f);
            Material trousers = Cloth(shader, new Color(.19f, .18f, .21f), .14f);
            Material leather = Cloth(shader, new Color(.14f, .09f, .075f), .29f);
            Material tie = Cloth(shader, new Color(.54f, .115f, .095f), .25f);
            Material skin = Cloth(shader, new Color(.83f, .57f, .37f), .18f);
            Material brass = Cloth(shader, new Color(.82f, .56f, .19f), .35f);

            body = Joint(originalModel, "CEO white-shirt body", Vector3.zero);
            AddPart(body, "Wide trousers waist", trousers);
            AddPart(body, "Rounded shirt and shoulders", shirt).localScale = new Vector3(1.04f, 1f, 1f);
            AddPart(body, "Collar", collar);
            BuildHead(shader, skin);
            AddPart(body, "Shirt placket", seam);
            AddPart(body, "Left pointed collar", collar);
            AddPart(body, "Right pointed collar", collar);
            AddPart(body, "Red tie", tie);
            AddPart(body, "Gold tie clip", brass);

            BuildJacket(jacket, lapel);
            leftArm = MakeArm(-1, jacket, collar, skin);
            rightArm = MakeArm(1, jacket, collar, skin);
            MakeLeg(-1, trousers, leather, out leftHip, out leftKnee, out leftShoe);
            MakeLeg(1, trousers, leather, out rightHip, out rightKnee, out rightShoe);
            foreach (Renderer renderer in head.GetComponentsInChildren<Renderer>(true))
                renderer.enabled = false;
            previousPosition = transform.position;
            MakeFootDust();
            return true;
        }

        private void LateUpdate()
        {
            if (!boss || (!body && !Build())) return;
            Vector3 position = transform.position;
            if (!originalModel.gameObject.activeInHierarchy)
            {
                previousPosition = position;
                filteredSpeed = walkWeight = walkPhase = 0f;
                return;
            }

            Vector3 displacement = position - previousPosition;
            displacement.y = 0f;
            previousPosition = position;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            // The Boss moves in FixedUpdate; smooth the samples before driving the render-frame gait.
            float distance = displacement.magnitude;
            float observedSpeed = distance < .55f ? distance / dt : 0f;
            filteredSpeed = Mathf.Lerp(filteredSpeed, observedSpeed, 1f - Mathf.Exp(-dt * 15f));
            walkWeight = Mathf.MoveTowards(walkWeight, Mathf.Clamp01(filteredSpeed / .7f), dt * 7f);
            float previousPhase = walkPhase;
            walkPhase = Mathf.Repeat(walkPhase + filteredSpeed * dt / StrideLength, 1f);
            float sway = Mathf.Sin(walkPhase * 2f * Mathf.PI);
            body.localPosition = new Vector3(.017f * sway, .019f * sway * sway, 0f) * walkWeight;

            float leftForward = Step(leftHip, leftKnee, leftShoe, walkPhase);
            float rightPhase = Mathf.Repeat(walkPhase + .5f, 1f);
            float rightForward = Step(rightHip, rightKnee, rightShoe, rightPhase);
            PoseArm(leftArm, originalLeftArm, originalLeftElbow, -leftForward * 126f, -19f, dt);
            PoseArm(rightArm, originalRightArm, originalRightElbow, -rightForward * 126f, 19f, dt);
            if (walkWeight > .75f && filteredSpeed > .55f)
            {
                if (walkPhase < previousPhase) Puff(leftShoe);
                if (rightPhase < Mathf.Repeat(previousPhase + .5f, 1f)) Puff(rightShoe);
            }

        }

        private float Step(Transform hip, Transform knee, Transform shoe, float cycle)
        {
            const float halfTravel = StrideLength * StanceFraction * .5f;
            float forward;
            float lift = 0f;
            if (cycle < StanceFraction)
            {
                forward = Mathf.Lerp(halfTravel, -halfTravel, cycle / StanceFraction);
            }
            else
            {
                float swing = (cycle - StanceFraction) / (1f - StanceFraction);
                forward = Mathf.Lerp(-halfTravel, halfTravel, Mathf.SmoothStep(0f, 1f, swing));
                lift = Mathf.Sin(swing * Mathf.PI) * .175f;
            }

            forward *= walkWeight;
            float down = hip.localPosition.y + body.localPosition.y - AnkleHeight - lift * walkWeight;
            float reachSquared = forward * forward + down * down;
            float kneeCos = (reachSquared - UpperLegLength * UpperLegLength - LowerLegLength * LowerLegLength)
                / (2f * UpperLegLength * LowerLegLength);
            float bend = -Mathf.Acos(Mathf.Clamp(kneeCos, -1f, 1f));
            float hipAngle = Mathf.Atan2(forward, down) - Mathf.Atan2(
                LowerLegLength * Mathf.Sin(bend), UpperLegLength + LowerLegLength * Mathf.Cos(bend));
            hip.localRotation = Quaternion.Euler(hipAngle * Mathf.Rad2Deg, 0f, 0f);
            knee.localRotation = Quaternion.Euler(bend * Mathf.Rad2Deg, 0f, 0f);
            shoe.localRotation = Quaternion.Euler(-(hipAngle + bend) * Mathf.Rad2Deg, 0f, 0f);
            return forward;
        }

        private void PoseArm(Transform arm, Transform shoulder, Transform elbow, float swing, float spread, float dt)
        {
            if (shoulder && elbow)
            {
                Vector3 direction = body.InverseTransformDirection(elbow.position - shoulder.position);
                if (direction.sqrMagnitude > .001f && direction.y > -.42f)
                {
                    arm.localRotation = Quaternion.FromToRotation(Vector3.down, direction);
                    return;
                }
            }

            arm.localRotation = Quaternion.RotateTowards(arm.localRotation,
                Quaternion.Euler(swing, 0f, spread), 650f * dt);
        }

        private Transform MakeArm(int side, Material sleeve, Material cuff, Material skin)
        {
            Transform shoulder = Joint(body, side < 0 ? "Left shoulder" : "Right shoulder",
                new Vector3(side * .49f, 1.68f, 0f));
            AddPart(shoulder, "Rounded sleeve", sleeve);
            AddPart(shoulder, "Folded sleeve cuff", cuff);
            AddPart(shoulder, "Hand and wrist", skin);
            shoulder.localRotation = Quaternion.Euler(0f, 0f, side * 14f);
            return shoulder;
        }

        private void MakeLeg(int side, Material trousers, Material leather,
            out Transform hip, out Transform knee, out Transform shoe)
        {
            hip = Joint(body, side < 0 ? "Left hip" : "Right hip", new Vector3(side * .23f, .944f, .03f));
            AddPart(hip, "Upper trouser leg", trousers);
            knee = Joint(hip, "Knee", new Vector3(0f, -UpperLegLength, 0f));
            AddPart(knee, "Lower trouser leg", trousers);
            shoe = Joint(knee, "Shoe pivot", new Vector3(0f, -LowerLegLength, 0f));
            AddPart(shoe, "Rounded leather shoe", leather);
        }

        private Material Cloth(Shader shader, Color color, float smoothness)
        {
            var material = new Material(shader) { color = color };
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            resources.Add(material);
            return material;
        }

        private static Transform Joint(Transform parent, string jointName, Vector3 offset)
        {
            Transform joint = new GameObject(jointName).transform;
            joint.SetParent(parent, false);
            joint.localPosition = offset;
            return joint;
        }

        private void MakeFootDust()
        {
            var shader = Shader.Find("Sprites/Default");
            if (!shader) return;

            var texture = new Texture2D(16, 16, TextureFormat.RGBA32, false);
            for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
            {
                float radius = new Vector2((x - 7.5f) / 7.5f, (y - 7.5f) / 7.5f).sqrMagnitude;
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(1f - radius)));
            }
            texture.Apply();
            var material = new Material(shader) { mainTexture = texture };
            resources.Add(texture);
            resources.Add(material);

            footDust = Joint(transform, "CEO footstep dust", Vector3.zero).gameObject.AddComponent<ParticleSystem>();
            var main = footDust.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = .23f;
            main.startSpeed = 0f;
            main.startSize = .09f;
            main.startColor = new Color(.75f, .59f, .43f, .23f);
            main.maxParticles = 24;
            var emission = footDust.emission;
            emission.enabled = false;
            var shape = footDust.shape;
            shape.enabled = false;
            var fade = footDust.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            var renderer = footDust.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private void Puff(Transform shoe)
        {
            if (!footDust) return;
            if (!footDust.isPlaying) footDust.Play();

            Vector3 foot = shoe.position;
            foot.y = transform.position.y + .06f;
            for (int i = -1; i <= 1; i++)
            {
                footDust.Emit(new ParticleSystem.EmitParams
                {
                    position = foot + body.right * (i * .045f),
                    velocity = Vector3.up * .15f + body.right * (i * .20f)
                }, 1);
            }
        }

        private Transform AddPart(Transform parent, string partName, Material material)
        {
            ModelPart part = modelParts[partName];
            if (!meshes.TryGetValue(partName, out Mesh mesh))
            {
                mesh = new Mesh { name = partName, vertices = part.vertices, triangles = part.triangles };
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                meshes.Add(partName, mesh);
                resources.Add(mesh);
            }

            GameObject node = Joint(parent, partName, part.offset).gameObject;
            node.AddComponent<MeshFilter>().sharedMesh = mesh;
            node.AddComponent<MeshRenderer>().sharedMaterial = material;
            return node.transform;
        }

        private void BuildHead(Shader shader, Material skin)
        {
            Transform skull = Joint(body, "CEO 3D head", new Vector3(0f, 2.235f, -.025f));
            Material faceSkin = Cloth(shader, new Color(.91f, .64f, .45f), .24f);
            Material cheek = Cloth(shader, new Color(.94f, .56f, .39f), .24f);
            Material lip = Cloth(shader, new Color(.75f, .37f, .25f), .32f);
            Material mouth = Cloth(shader, new Color(.215f, .044f, .056f), .14f);
            Material tongue = Cloth(shader, new Color(.81f, .31f, .33f), .31f);
            Material enamel = Cloth(shader, new Color(1f, .92f, .72f), .32f);
            Material gold = Cloth(shader, new Color(.97f, .64f, .16f), .50f);
            Material hair = Cloth(shader, new Color(.045f, .14f, .137f), .36f);
            Material hairLight = Cloth(shader, new Color(.061f, .18f, .175f), .36f);
            Material pupil = Cloth(shader, new Color(.065f, .038f, .024f), .22f);

            Ellipsoid(body, "Neck seated inside collar", new Vector3(0f, 1.93f, 0f),
                new Vector3(.15f, .13f, .133f), skin);

            const float MouthWidth = .268f;
            const float MouthHeight = .166f;
            const float MouthCenter = -.126f;

            // An open front in the actual skull mesh, with interior walls leading to a recessed cavity.
            Surface(skull, "Rounded skull with open jaw", faceSkin, 33, false, (a, row) =>
            {
                float x, y, z;
                if (row <= 16)
                {
                    float u = row / 16f;
                    x = Mathf.Lerp(MouthWidth, .447f, u) * Mathf.Cos(a);
                    y = Mathf.Lerp(MouthCenter, 0f, u) + Mathf.Lerp(MouthHeight, .412f, u) * Mathf.Sin(a);
                    z = FaceSurface(x, y);
                }
                else
                {
                    float b = (row - 16f) / 16f * Mathf.PI * .5f;
                    x = .447f * Mathf.Cos(b) * Mathf.Cos(a);
                    y = .412f * Mathf.Cos(b) * Mathf.Sin(a);
                    z = .327f * Mathf.Sin(b);
                }
                return new Vector3(x, y, z);
            });
            Surface(skull, "Mouth interior", mouth, 13, true, (a, row) =>
            {
                float u = row / 12f;
                float x = MouthWidth * Mathf.Cos(a) * (1f - u);
                float y = MouthCenter + MouthHeight * Mathf.Sin(a) * (1f - u);
                return new Vector3(x, y, FaceSurface(x, y) + .115f * Mathf.Sin(u * Mathf.PI * .5f));
            });
            Loop(skull, "Soft lip contour", lip, .018f, a =>
            {
                float x = MouthWidth * Mathf.Cos(a);
                float y = MouthCenter + MouthHeight * Mathf.Sin(a);
                return new Vector3(x, y, FaceSurface(x, y) - .008f);
            });
            Ellipsoid(skull, "Tongue", new Vector3(0f, -.243f, -.229f),
                new Vector3(.129f, .035f, .035f), tongue);
            for (int i = 0; i < 5; i++)
            {
                float x = (i - 2f) * .084f;
                float y = MouthCenter + MouthHeight * Mathf.Sqrt(1f - x * x / (MouthWidth * MouthWidth)) - .026f;
                Transform tooth = Ellipsoid(skull, "Upper tooth", new Vector3(x, y, FaceSurface(x, y) + .009f),
                    new Vector3(.038f, .032f, .028f), i == 3 ? gold : enamel);
                tooth.localRotation = Quaternion.Euler(0f, x * 65f, (i - 2f) * 2f);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                float cheekX = side * .293f;
                Ellipsoid(skull, "Round cheek", new Vector3(cheekX, -.026f, FaceSurface(cheekX, -.026f) + .022f),
                    new Vector3(.100f, .077f, .042f), faceSkin);
                Ellipsoid(skull, "Cheek tint", new Vector3(cheekX + side * .014f, -.023f, FaceSurface(cheekX, -.026f) - .015f),
                    new Vector3(.037f, .019f, .006f), cheek);
                Ellipsoid(skull, "Ear", new Vector3(side * .420f, .002f, .007f),
                    new Vector3(.062f, .081f, .052f), faceSkin);
                Ellipsoid(skull, "Ear recess", new Vector3(side * .445f, .000f, -.034f),
                    new Vector3(.024f, .039f, .010f), cheek);

                float eyeX = side * .152f;
                float eyeZ = FaceSurface(eyeX, .169f) - .017f;
                Transform eye = Ellipsoid(skull, "Squinting eye", new Vector3(eyeX, .169f, eyeZ),
                    new Vector3(.077f, .039f, .022f), enamel);
                eye.localRotation = Quaternion.Euler(0f, -side * 15f, side * 21f);
                Ellipsoid(skull, "Pupil", new Vector3(eyeX - side * .014f, .167f, eyeZ - .018f),
                    new Vector3(.023f, .027f, .011f), pupil);
                Transform eyebrow = Ellipsoid(skull, "Angled eyebrow", new Vector3(eyeX, .218f, eyeZ - .002f),
                    new Vector3(.101f, .026f, .027f), hair);
                eyebrow.localRotation = eye.localRotation;
            }

            Ellipsoid(skull, "Nose", new Vector3(0f, .112f, -.333f),
                new Vector3(.087f, .050f, .053f), cheek);
            Loop(skull, "Gold monocle", gold, .014f, a =>
                new Vector3(.155f + .105f * Mathf.Cos(a), .175f + .095f * Mathf.Sin(a),
                    -.324f + .029f * Mathf.Cos(a)));
            Ellipsoid(skull, "Monocle hinge", new Vector3(.261f, .158f, -.295f),
                new Vector3(.022f, .026f, .018f), gold);

            Surface(skull, "Full swept hair from crown to nape", hair, 25, false,
                (angle, row) => HairPoint(angle, row / 24f));
            for (int i = 0; i < 3; i++)
            {
                var lockMesh = Ellipsoid(skull, "Swept teal lock", new Vector3(-.13f + i * .09f,
                    .325f + i * .034f, -.257f + i * .018f),
                    new Vector3(.203f - i * .014f, .062f, .078f), i == 1 ? hairLight : hair);
                lockMesh.localRotation = Quaternion.Euler(-11f, 11f, 22f + i * 3f);
            }
            Transform quiff = Ellipsoid(skull, "Side sweep tip", new Vector3(.266f, .376f, -.173f),
                new Vector3(.133f, .064f, .070f), hair);
            quiff.localRotation = Quaternion.Euler(-8f, 12f, 44f);
        }

        private void BuildJacket(Material fabric, Material lapel)
        {
            // These rows follow the existing shirt silhouette with a small cloth clearance.
            Vector4[] profile =
            {
                new Vector4(.975f, .325f, .251f, 0f),
                new Vector4(1.055f, .485f, .363f, -.004f),
                new Vector4(1.24f, .637f, .475f, -.055f),
                new Vector4(1.45f, .632f, .449f, -.045f),
                new Vector4(1.65f, .59f, .365f, 0f),
                new Vector4(1.80f, .507f, .302f, 0f),
                new Vector4(1.88f, .339f, .245f, 0f),
                new Vector4(1.91f, .206f, .170f, 0f)
            };
            float[] opening = { .44f, .32f, .24f, .29f, .44f, .61f, .69f, .76f };
            JacketPanel("Open navy jacket", fabric, profile, 0, profile.Length, 48,
                (row, f) => Mathf.Lerp(opening[row], 2f * Mathf.PI - opening[row], f), 0f);

            float[] fold = { .015f, .115f, .25f, .34f, .22f, .085f };
            for (int side = -1; side <= 1; side += 2)
            {
                int foldSide = side;
                JacketPanel(side < 0 ? "Left lapel" : "Right lapel", lapel, profile, 2, 6, 4,
                    (row, f) => foldSide * (opening[row] + f * fold[row - 2]), .009f);
            }
        }

        private void JacketPanel(string part, Material material, Vector4[] profile,
            int firstRow, int rows, int steps, System.Func<int, float, float> angle, float offset)
        {
            int columns = steps + 1;
            var vertices = new Vector3[rows * columns];
            var triangles = new int[(rows - 1) * steps * 6];
            int triangle = 0;
            for (int row = 0; row < rows; row++)
            for (int column = 0; column < columns; column++)
            {
                int index = row * columns + column;
                Vector4 ring = profile[firstRow + row];
                float a = angle(firstRow + row, (float)column / steps);
                vertices[index] = new Vector3((ring.y + offset) * Mathf.Sin(a), ring.x,
                    ring.w - (ring.z + offset) * Mathf.Cos(a));
                if (column == steps || row == rows - 1) continue;
                int nextRow = index + columns;
                bool reversed = angle(firstRow + row, 1f) < angle(firstRow + row, 0f);
                triangles[triangle++] = index;
                triangles[triangle++] = reversed ? index + 1 : nextRow;
                triangles[triangle++] = reversed ? nextRow : index + 1;
                triangles[triangle++] = index + 1;
                triangles[triangle++] = reversed ? nextRow + 1 : nextRow;
                triangles[triangle++] = reversed ? nextRow : nextRow + 1;
            }

            var mesh = new Mesh { name = part, vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            resources.Add(mesh);
            RenderHeadPart(body, part, mesh, material);
        }

        private static Vector3 HairPoint(float angle, float fraction, float lift = 0f)
        {
            float facing = Mathf.Cos(angle);
            float back = Mathf.Clamp01(-facing);
            float front = Mathf.Clamp01(facing);
            // High at the forehead, over the temples, then down to the nape.
            float hairline = 1.68f + .51f * back - .77f * front * front;
            hairline += .045f * Mathf.Sin(2f * angle) * front;
            float t = fraction * hairline;
            float ridges = .008f * Mathf.Sin(10f * angle + 1.7f * t) * Mathf.Sin(t);
            float extra = lift + ridges;
            return new Vector3((.469f + extra) * Mathf.Sin(t) * Mathf.Sin(angle),
                (.438f + extra) * Mathf.Cos(t), -(.352f + extra) * Mathf.Sin(t) * facing);
        }

        private static float FaceSurface(float x, float y)
        {
            return -.327f * Mathf.Sqrt(Mathf.Max(0f, 1f - x * x / (.447f * .447f) - y * y / (.412f * .412f)));
        }

        private Transform Ellipsoid(Transform parent, string part, Vector3 position, Vector3 radii, Material material)
        {
            if (!meshes.TryGetValue("Head ellipsoid", out Mesh mesh))
            {
                mesh = MakeSurface("Head ellipsoid", 21, false, (a, row) =>
                {
                    float t = row / 20f * Mathf.PI;
                    return new Vector3(Mathf.Sin(t) * Mathf.Cos(a), Mathf.Sin(t) * Mathf.Sin(a), -Mathf.Cos(t));
                });
                meshes.Add("Head ellipsoid", mesh);
            }
            Transform node = RenderHeadPart(parent, part, mesh, material);
            node.localPosition = position;
            node.localScale = radii;
            return node;
        }

        private void Loop(Transform parent, string part, Material material, float radius,
            System.Func<float, Vector3> path)
        {
            Surface(parent, part, material, 11, false, (a, row) =>
            {
                Vector3 tangent = (path(a + .01f) - path(a - .01f)).normalized;
                Vector3 across = Vector3.Cross(tangent, Vector3.forward).normalized;
                float circle = row * 2f * Mathf.PI / 10f;
                return path(a) + radius * (Mathf.Cos(circle) * across + Mathf.Sin(circle) * Vector3.forward);
            });
        }

        private void Surface(Transform parent, string part, Material material, int rows, bool flip,
            System.Func<float, int, Vector3> sample)
        {
            RenderHeadPart(parent, part, MakeSurface(part, rows, flip, sample), material);
        }

        private Mesh MakeSurface(string part, int rows, bool flip, System.Func<float, int, Vector3> sample)
        {
            const int sides = 48;
            var vertices = new Vector3[rows * sides];
            var triangles = new int[(rows - 1) * sides * 6];
            int index = 0;
            for (int row = 0; row < rows; row++)
            for (int side = 0; side < sides; side++)
            {
                int a = row * sides + side;
                vertices[a] = sample(side * 2f * Mathf.PI / sides, row);
                if (row == rows - 1) continue;
                int b = row * sides + (side + 1) % sides;
                triangles[index++] = a;
                triangles[index++] = flip ? a + sides : b;
                triangles[index++] = flip ? b : a + sides;
                triangles[index++] = b;
                triangles[index++] = flip ? a + sides : b + sides;
                triangles[index++] = flip ? b + sides : a + sides;
            }
            var mesh = new Mesh { name = part, vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            resources.Add(mesh);
            return mesh;
        }

        private static Transform RenderHeadPart(Transform parent, string part, Mesh mesh, Material material)
        {
            Transform node = Joint(parent, part, Vector3.zero);
            node.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            node.gameObject.AddComponent<MeshRenderer>().sharedMaterial = material;
            return node;
        }

        private void OnDestroy()
        {
            foreach (Object resource in resources)
                if (resource) Destroy(resource);
        }
    }
}
