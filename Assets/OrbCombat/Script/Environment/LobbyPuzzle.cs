using UnityEngine;

namespace OrbCombat
{
    public sealed class LobbyPuzzle : MonoBehaviour
    {
        public EnemyBase securityGuard;
        public EnemyBase lobbyGuard;
        public Transform gate;
        public Transform crate;
        public Transform cratePlate;
        public Transform securityDoor;
        public Transform elevatorDoor;
        public Transform rotor;
        public Transform lobbyPlate;
        public BoxCollider crateCollider;
        public Mesh pressureDeskMesh;
        public Material deskMaterial;
        private PuzzleObjectCue deskCue;
        private int deskHits;
        private Vector3 closedGatePosition;
        [SerializeField] private Light gateLight;
        private bool gateLifting;

        private static readonly Vector3 SouthSeat = new Vector3(2f, 0f, -1.35f);
        private static readonly Vector3 LobbyArrival = new Vector3(5.05f, 0f, 0f);
        private bool gateOpen, guardActive, guardHeld, guardExiting, guardDelivered;
        private bool lobbyGuardAlerted;
        private bool onPlate, plateTurnQueued, plateTurnedSinceCapture;
        private Vector3 guardOffset, playerOffset;
        private bool carryPlayer;
        private float angle, destination;
        private AudioSource doorAudio;

        private AudioClip impactClip;
        private AudioSource impactAudio;

        private void Awake()
        {
            PuzzleObjectCue.FitDesk(crateCollider, pressureDeskMesh, deskMaterial);
            deskCue = PuzzleObjectCue.Attach(crateCollider);
            closedGatePosition = gate.localPosition;
            impactClip = Resources.Load<AudioClip>("OrbCombatPuzzleImpactLoud");
            if (impactClip)
            {
                impactAudio = gameObject.AddComponent<AudioSource>();
                impactAudio.playOnAwake = false;
                impactAudio.spatialBlend = 0f;
            }

            AudioClip clip = Resources.Load<AudioClip>("OrbCombatRevolvingDoor");
            if (!clip) return;

            doorAudio = rotor.gameObject.AddComponent<AudioSource>();
            doorAudio.playOnAwake = false;
            doorAudio.spatialBlend = 0f;
            doorAudio.volume = .55f;
            doorAudio.clip = clip;
        }
        private int securityExitStep;
        private static readonly Vector3 CrateStart = new Vector3(-2.65f, .46f, -1.04f);
        private static readonly Vector3 CrateEnd = CrateStart + Vector3.right * 1.2f;
        private const float CrateWobbleDuration = .32f;
        private float crateWobble;
        private bool crateSliding, crateWasHit;
        private static readonly Vector3[] SecurityExitRoute =
        {
            new Vector3(-2.74f, 0f, -5.12f),
            new Vector3(-1.5f, 0f, -4.45f)
        };

        public bool SecurityGuardActive => guardActive;
        public bool GuardDelivered => guardDelivered;
        private bool Turning => !Mathf.Approximately(angle, destination);

        public string Objective
        {
            get
            {
                if (!gateOpen) return crateWasHit
                    ? "Land three Rage hits through the slot to slide the desk. Hits carry over."
                    : "Build Rage, then shoot the marked desk through the slot.";
                if (!guardActive) return "The shutter is open. Walk through security.";

                if (guardDelivered) return "Use the CEO mouth to defeat the security guard.";
                if (!guardHeld) return "Push a door wing to enter the lobby. Let the security guard follow into a compartment.";
                return "Step on the lobby plate to turn clockwise. Step off and back on for each quarter-turn.";
            }
        }

        public void ResetPuzzle()
        {
            lobbyGuardAlerted = false;
            gateOpen = guardActive = guardHeld = guardExiting = guardDelivered = false;
            onPlate = plateTurnQueued = plateTurnedSinceCapture = carryPlayer = false;
            angle = destination = 0f;
            if (doorAudio) doorAudio.Stop();
            securityExitStep = 0;
            rotor.rotation = Quaternion.identity;
            gate.gameObject.SetActive(true);
            gate.localPosition = closedGatePosition;
            gateLifting = false;
            if (gateLight) gateLight.enabled = false;
            crateSliding = crateWasHit = false;
            crateWobble = 0f;
            deskHits = 0;
            deskCue.Set(0);
            crate.localPosition = CrateStart;
            crate.localRotation = Quaternion.identity;
            cratePlate.localPosition = new Vector3(-2.65f, 0.015f, -1.04f);
            securityDoor.gameObject.SetActive(true);
            elevatorDoor.gameObject.SetActive(true);
        }

        public bool IsLockedCrate(Collider surface) => !gateOpen && surface == crateCollider;

        public bool TryHitCrate(Collider surface, OrbController orb)
        {
            if (surface != crateCollider) return false;
            if (impactAudio) impactAudio.PlayOneShot(impactClip);
            if (!IsLockedCrate(surface)) return false;
            crateWasHit = true;
            if (!crateSliding && !gateLifting)
            {
                if (orb.BurstSequence != 0 && ++deskHits >= 3)
                {
                    crateSliding = true;
                    crateWobble = 0f;
                    crate.localRotation = Quaternion.identity;
                }
                else
                {
                    crateWobble = CrateWobbleDuration;
                }
                deskCue.Set(deskHits);
            }
            return true;
        }

        private void UpdateCrate(float dt)
        {
            if (gateLifting)
            {
                Vector3 raised = closedGatePosition + Vector3.up * 2.4f;
                gate.localPosition = Vector3.MoveTowards(gate.localPosition, raised, 8f * dt);
                if (gate.localPosition == raised)
                {
                    gateOpen = true;
                    gateLifting = false;
                }
                Physics.SyncTransforms();
            }
            if (crateSliding)
            {
                crate.localPosition = Vector3.MoveTowards(crate.localPosition, CrateEnd, 6.5f * dt);
                if (crate.localPosition == CrateEnd)
                {
                    crateSliding = false;
                    gateLifting = true;
                    if (gateLight) gateLight.enabled = true;
                    deskCue.Set(3, true);
                    cratePlate.localPosition += Vector3.up * .08f;
                }
                Physics.SyncTransforms();
            }
            else if (crateWobble > 0f)
            {
                crateWobble = Mathf.Max(0f, crateWobble - dt);
                float remaining = crateWobble / CrateWobbleDuration;
                float tilt = Mathf.Sin((1f - remaining) * 5f * Mathf.PI) * 5f * remaining;
                crate.localRotation = Quaternion.Euler(0f, tilt, 0f);
                Physics.SyncTransforms();
            }
        }

        public Vector3 ChaseTarget(EnemyBase enemy, Vector3 playerPosition)
        {
            bool playerAtLobbyDoor = playerPosition.x >= 3.15f && Mathf.Abs(playerPosition.z) < .8f;
            bool playerInLobby = playerPosition.x >= 4.35f;
            if (enemy == lobbyGuard)
            {
                lobbyGuardAlerted |= playerInLobby || playerAtLobbyDoor;
                if (!lobbyGuardAlerted) return lobbyGuard.SpawnPosition;
                return playerInLobby || playerAtLobbyDoor ? playerPosition : LobbyArrival;
            }
            if (enemy != securityGuard) return playerPosition;
            if (guardDelivered) return playerInLobby || playerAtLobbyDoor ? playerPosition : LobbyArrival;
            if (guardExiting) return LobbyArrival;
            // Once the player's inside the door or across the partition, approach through the south opening.
            if (playerPosition.x > 4.35f || InCompartment(playerPosition))
                return enemy.transform.position.z > -2.75f && Mathf.Abs(enemy.transform.position.x - 2f) < .7f
                    ? SouthSeat : new Vector3(2f, 0f, -2.57f);
            return playerPosition;
        }

        public bool TryLeaveSecurityOffice(float dt, EnemyBase enemy, LevelManager level)
        {
            if (enemy != securityGuard || securityExitStep >= SecurityExitRoute.Length) return false;
            Vector3 delta = CombatPhysics.Flat(SecurityExitRoute[securityExitStep] - enemy.transform.position);
            if (delta.sqrMagnitude < .01f)
            {
                securityExitStep++;
                return true;
            }
            CombatPhysics.Move(enemy.transform, Vector3.ClampMagnitude(delta, dt * 2.45f),
                enemy.Movement.collisionRadius, level.Walls);
            return true;
        }

        private void TryPushDoor(PlayerController player)
        {
            if (Turning || guardExiting || !InCompartment(player.transform.position)) return;

            Vector3 offset = CombatPhysics.Flat(player.transform.position - rotor.position);
            Vector3 clockwise = Vector3.Cross(Vector3.up, offset.normalized);
            float tangentInput = Vector3.Dot(clockwise, player.MovementInput);
            if (Mathf.Abs(tangentInput) < .35f) return;

            // Each settled compartment is centered on a cardinal axis.
            Vector3 axis = Mathf.Abs(offset.x) > Mathf.Abs(offset.z)
                ? Vector3.right * Mathf.Sign(offset.x) : Vector3.forward * Mathf.Sign(offset.z);
            float turnSign = Mathf.Sign(tangentInput);
            Vector3 side = Vector3.Cross(Vector3.up, axis) * turnSign;
            Vector3 towardWing = (side - axis).normalized;
            float distanceToWing = -Vector3.Dot(offset, towardWing);
            if (distanceToWing <= player.collisionRadius + .35f &&
                Vector3.Dot(player.MovementInput, towardWing) > .25f)
                StartTurn(turnSign * 90f, player);
        }

        public bool Holds(EnemyBase enemy) => enemy == securityGuard && guardHeld;
        public bool DrivesExit(EnemyBase enemy) => enemy == securityGuard && guardExiting;

        private bool InCompartment(Vector3 position)
        {
            float radius = CombatPhysics.Flat(position - rotor.position).magnitude;
            return radius > .69f && radius < 1.93f;
        }

        private void StartTurn(float delta, PlayerController player)
        {
            if (Turning || guardExiting) return;
            destination = angle + delta;
            if (doorAudio) doorAudio.Play();
            carryPlayer = InCompartment(player.transform.position);
            if (carryPlayer)
            {
                Vector3 relative = player.transform.position - rotor.position;
                Vector3 direction = Mathf.Abs(relative.x) > Mathf.Abs(relative.z)
                    ? Vector3.right * Mathf.Sign(relative.x) : Vector3.forward * Mathf.Sign(relative.z);
                playerOffset = Quaternion.Euler(0f, -angle, 0f) *
                    (direction * 1.3f + Vector3.up * relative.y);
            }
        }

        public bool Tick(float dt, PlayerController player)
        {
            UpdateCrate(dt);
            Vector3 playerPosition = player.transform.position;
            if (gateOpen && !guardActive && playerPosition.x > -5.85f)
            {
                guardActive = true;
                securityDoor.gameObject.SetActive(false);
                Physics.SyncTransforms();
            }

            if (!Turning && guardActive && !guardHeld && !guardExiting && !guardDelivered &&
                InCompartment(securityGuard.transform.position))
            {
                Vector3 relative = CombatPhysics.Flat(securityGuard.transform.position - rotor.position);
                if (relative.z < -.8f && Mathf.Abs(relative.x) < -.65f * relative.z)
                {
                    guardOffset = Quaternion.Euler(0f, -angle, 0f) *
                        (CombatPhysics.At(SouthSeat, securityGuard.transform.position.y) - rotor.position);
                    guardHeld = true;
                    securityGuard.Movement.ResetState();
                }
            }

            TryPushDoor(player);

            bool pressing = CombatPhysics.Flat(playerPosition - lobbyPlate.position).sqrMagnitude < .64f;
            if (pressing && !onPlate) plateTurnQueued = true;
            onPlate = pressing;
            if (plateTurnQueued && !Turning && !guardExiting)
            {
                plateTurnQueued = false;
                if (guardHeld) plateTurnedSinceCapture = true;
                StartTurn(90f, player);
            }

            bool playerWasCarried = Turning && carryPlayer;
            if (Turning)
            {
                angle = Mathf.MoveTowards(angle, destination, dt * 210f);
                rotor.rotation = Quaternion.Euler(0f, angle, 0f);
                if (playerWasCarried)
                    player.transform.position = rotor.position + rotor.rotation * playerOffset;
                if (!Turning)
                {
                    angle = destination = Mathf.Repeat(angle, 360f);
                    carryPlayer = false;
                }
                Physics.SyncTransforms();
            }

            if (guardHeld)
            {
                Vector3 offset = rotor.rotation * guardOffset;
                securityGuard.transform.position = rotor.position + offset;
                if (!Turning && plateTurnedSinceCapture && offset.x > 1f)
                {
                    guardHeld = false;
                    guardExiting = true;
                }
                Physics.SyncTransforms();
            }
            if (guardExiting && securityGuard.transform.position.x >= LobbyArrival.x - .1f)
            {
                guardExiting = false;
                guardDelivered = true;
            }
            return playerWasCarried;
        }

        public void UnlockElevator()
        {
            if (elevatorDoor.gameObject.activeSelf) elevatorDoor.gameObject.SetActive(false);
        }
    }
}
