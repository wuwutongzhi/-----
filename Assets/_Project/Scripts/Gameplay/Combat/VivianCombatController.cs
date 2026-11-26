using System;
using Animancer;
using UnityEngine;
using UnityEngine.InputSystem;
using WWShader.ZZZ;

namespace DesktopGame
{
    public enum CombatState
    {
        Idle,
        Walk,
        Run,
        RunStop,
        TurnBack,
        Evade,
        Attack,
        AttackRecovery,
        ExSpecial,
        UltimateStart,
        UltimateMain,
        UltimateEnd
    }

    /// <summary>
    /// Animancer 8 Pro combat controller for Vivian in CombatGame.unity.
    /// Supports WASD locomotion (Walk/Run), RunStop (急停), TurnBack (折返),
    /// Shift Evade/Dash + Rush Attack, LMB 4-Hit Combo with input buffering & _End recovery,
    /// E-key ExSpecial, and R-key Cinematic Ultimate Cutscene.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class VivianCombatController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private AnimancerComponent _animancer;
        [SerializeField] private VivianCombatClipSet _clips;
        [SerializeField] private CombatCameraRig _cameraRig;

        [Header("Movement Tuning")]
        [SerializeField] private float _walkSpeed = 2.4f;
        [SerializeField] private float _runSpeed = 5.9f;
        [SerializeField] private float _turnSpeedDeg = 760f;
        [SerializeField] private float _evadeSpeed = 11.2f;
        [SerializeField] private float _gravity = 24f;

        private CharacterController _cc;
        private WWZZZCharacterRig _zzzRig;
        private Transform _bipRoot;
        private Vector3 _bipRestLocalPos;

        private CombatState _state = CombatState.Idle;
        private AnimancerState _activeBodyState;
        private string _activeClipLabel = "Idle";

        private float _stateTime;
        private float _runHeldTime;
        private Vector3 _planarVelocity;
        private float _verticalVelocity;
        private bool _paused;

        // Combo & attack tracking
        private int _comboIndex; // 0..3 for 4-hit normal combo, -1 for rush
        private bool _comboBuffered;
        private bool _attackIsRush;
        private float _attackLungeSpeed;
        private float _evadeCooldown;

        public CombatState State => _state;
        public int ComboStep => _state == CombatState.Attack ? (_attackIsRush ? 1 : _comboIndex + 1) : 0;
        public string ActiveClipLabel => _activeClipLabel;
        public bool IsInUltimate => _state is CombatState.UltimateStart or CombatState.UltimateMain or CombatState.UltimateEnd;

        public event Action<string, int, string> StatusChanged;
        public event Action<bool, string> CutsceneChanged;

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
            _zzzRig = GetComponent<WWZZZCharacterRig>();
            if (_animancer == null)
                _animancer = GetComponent<AnimancerComponent>();

            if (_animancer != null)
            {
                if (_animancer.Animator == null)
                    _animancer.Animator = GetComponent<Animator>();
                if (_animancer.Animator != null)
                    _animancer.Animator.runtimeAnimatorController = null;

                _animancer.Layers[0].Weight = 1f;
                _animancer.Layers[0].SetDebugName("CombatBody");
                _animancer.Layers[1].Weight = 1f;
                _animancer.Layers[1].IsAdditive = false;
                _animancer.Layers[1].SetDebugName("CombatFacial");
            }

            _bipRoot = transform.Find("Bip001");
            if (_bipRoot != null)
                _bipRestLocalPos = _bipRoot.localPosition;
        }

        private void Start()
        {
            EnterIdle(0f);
            PlayFacial(_clips != null ? _clips.FacialIdle : null, 0f);
        }

        public void SetPaused(bool paused)
        {
            _paused = paused;
            if (_animancer != null && _animancer.IsGraphInitialized)
                _animancer.Graph.Speed = paused ? 0f : 1f;
        }

        public void ResetToArenaCenter()
        {
            if (IsInUltimate)
                EndUltimateEffects();

            _cc.enabled = false;
            transform.position = Vector3.zero;
            transform.rotation = Quaternion.identity;
            _cc.enabled = true;

            _planarVelocity = Vector3.zero;
            _verticalVelocity = 0f;
            _runHeldTime = 0f;
            _comboBuffered = false;
            EnterIdle(0.1f);
            PlayFacial(_clips != null ? _clips.FacialIdle : null, 0.1f);
            _cameraRig?.ResetOrbitBehindTarget();
        }

        private void Update()
        {
            if (_paused)
                return;

            float dt = Time.deltaTime;
            _stateTime += dt;
            if (_evadeCooldown > 0f)
                _evadeCooldown -= dt;

            ReadInput(out Vector2 moveAxis, out bool walkMod, out bool evadePressed, out bool attackPressed, out bool exPressed, out bool ultPressed);
            Vector3 desiredMoveDir = ComputeCameraRelativeDir(moveAxis);
            bool hasMove = desiredMoveDir.sqrMagnitude > 0.01f;

            // Global high-priority R-key Ultimate trigger (available anytime outside ultimate)
            if (ultPressed && !IsInUltimate)
            {
                BeginUltimate();
                return;
            }

            switch (_state)
            {
                case CombatState.Idle:
                    UpdateIdle(dt, desiredMoveDir, hasMove, walkMod, evadePressed, attackPressed, exPressed);
                    break;
                case CombatState.Walk:
                    UpdateWalk(dt, desiredMoveDir, hasMove, walkMod, evadePressed, attackPressed, exPressed);
                    break;
                case CombatState.Run:
                    UpdateRun(dt, desiredMoveDir, hasMove, walkMod, evadePressed, attackPressed, exPressed);
                    break;
                case CombatState.RunStop:
                    UpdateRunStop(dt, desiredMoveDir, hasMove, walkMod, evadePressed, attackPressed, exPressed);
                    break;
                case CombatState.TurnBack:
                    UpdateTurnBack(dt, desiredMoveDir, hasMove, evadePressed, attackPressed, exPressed);
                    break;
                case CombatState.Evade:
                    UpdateEvade(dt, desiredMoveDir, hasMove, attackPressed, exPressed);
                    break;
                case CombatState.Attack:
                    UpdateAttack(dt, desiredMoveDir, hasMove, evadePressed, attackPressed, exPressed);
                    break;
                case CombatState.AttackRecovery:
                    UpdateAttackRecovery(dt, desiredMoveDir, hasMove, walkMod, evadePressed, attackPressed, exPressed);
                    break;
                case CombatState.ExSpecial:
                    UpdateExSpecial(dt, desiredMoveDir, hasMove, evadePressed);
                    break;
                case CombatState.UltimateStart:
                    UpdateUltimateStart(dt);
                    break;
                case CombatState.UltimateMain:
                    UpdateUltimateMain(dt);
                    break;
                case CombatState.UltimateEnd:
                    UpdateUltimateEnd(dt, desiredMoveDir, hasMove, evadePressed, attackPressed);
                    break;
            }

            ApplyCharacterMotion(dt);
        }

        private void LateUpdate()
        {
            // Keep horizontal Bip001 offset centered on CharacterController so combat clips never snap/drift,
            // while preserving authentic vertical jump/airborne arcs on Bip001.localPosition.y.
            if (_bipRoot != null)
            {
                Vector3 lp = _bipRoot.localPosition;
                _bipRoot.localPosition = new Vector3(_bipRestLocalPos.x, lp.y, _bipRestLocalPos.z);
            }

            if (_zzzRig != null)
                _zzzRig.PushProperties();
        }

        private void ReadInput(
            out Vector2 moveAxis,
            out bool walkMod,
            out bool evadePressed,
            out bool attackPressed,
            out bool exPressed,
            out bool ultPressed)
        {
            moveAxis = Vector2.zero;
            walkMod = false;
            evadePressed = false;
            attackPressed = false;
            exPressed = false;
            ultPressed = false;

            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.wKey.isPressed) moveAxis.y += 1f;
                if (kb.sKey.isPressed) moveAxis.y -= 1f;
                if (kb.dKey.isPressed) moveAxis.x += 1f;
                if (kb.aKey.isPressed) moveAxis.x -= 1f;
                if (moveAxis.sqrMagnitude > 1f) moveAxis.Normalize();

                walkMod = kb.leftAltKey.isPressed || kb.leftCtrlKey.isPressed;
                evadePressed = kb.leftShiftKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame;
                exPressed = kb.eKey.wasPressedThisFrame;
                ultPressed = kb.rKey.wasPressedThisFrame;
            }

            var mouse = Mouse.current;
            if (mouse != null && Cursor.lockState == CursorLockMode.Locked)
                attackPressed = mouse.leftButton.wasPressedThisFrame;
        }

        private Vector3 ComputeCameraRelativeDir(Vector2 moveAxis)
        {
            if (moveAxis.sqrMagnitude < 0.001f)
                return Vector3.zero;

            float camYaw = _cameraRig != null ? _cameraRig.Yaw : transform.eulerAngles.y;
            Quaternion yawRot = Quaternion.Euler(0f, camYaw, 0f);
            Vector3 dir = yawRot * new Vector3(moveAxis.x, 0f, moveAxis.y);
            dir.y = 0f;
            return dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.zero;
        }

        private void RotateToward(Vector3 dir, float dt, float speedMultiplier = 1f)
        {
            if (dir.sqrMagnitude < 0.001f)
                return;
            Quaternion targetRot = Quaternion.LookRotation(dir, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, _turnSpeedDeg * speedMultiplier * dt);
        }

        private void ApplyCharacterMotion(float dt)
        {
            if (_cc.isGrounded && _verticalVelocity < 0f)
                _verticalVelocity = -2f;
            else
                _verticalVelocity -= _gravity * dt;

            Vector3 motion = _planarVelocity + Vector3.up * _verticalVelocity;
            _cc.Move(motion * dt);
        }

        // --- State Updates ---

        private void UpdateIdle(float dt, Vector3 dir, bool hasMove, bool walkMod, bool evade, bool attack, bool ex)
        {
            _planarVelocity = Vector3.MoveTowards(_planarVelocity, Vector3.zero, 24f * dt);
            _runHeldTime = 0f;

            if (ex) { BeginExSpecial(dir); return; }
            if (evade && _evadeCooldown <= 0f) { BeginEvade(dir, hasMove); return; }
            if (attack) { BeginNormalAttack(0, dir); return; }
            if (hasMove)
            {
                if (walkMod) EnterWalk();
                else EnterRun();
            }
        }

        private void UpdateWalk(float dt, Vector3 dir, bool hasMove, bool walkMod, bool evade, bool attack, bool ex)
        {
            _runHeldTime = 0f;
            if (ex) { BeginExSpecial(dir); return; }
            if (evade && _evadeCooldown <= 0f) { BeginEvade(dir, hasMove); return; }
            if (attack) { BeginNormalAttack(0, dir); return; }
            if (!hasMove)
            {
                EnterIdle(0.18f);
                return;
            }
            if (!walkMod)
            {
                EnterRun();
                return;
            }

            RotateToward(dir, dt);
            _planarVelocity = Vector3.Lerp(_planarVelocity, dir * _walkSpeed, 1f - Mathf.Exp(-14f * dt));
        }

        private void UpdateRun(float dt, Vector3 dir, bool hasMove, bool walkMod, bool evade, bool attack, bool ex)
        {
            if (ex) { BeginExSpecial(dir); return; }
            if (evade && _evadeCooldown <= 0f) { BeginEvade(dir, hasMove); return; }
            if (attack) { BeginNormalAttack(0, dir); return; }

            if (!hasMove)
            {
                // Crisp ZZZ brake stop (急停) when releasing WASD after sprinting
                if (_runHeldTime >= 0.24f && _clips != null && _clips.RunEnd != null)
                    EnterRunStop();
                else
                    EnterIdle(0.16f);
                return;
            }

            if (walkMod)
            {
                EnterWalk();
                return;
            }

            // Sharp 180-degree reversal triggers TurnBack (折返急转)
            float alignment = Vector3.Dot(transform.forward, dir);
            if (_runHeldTime >= 0.28f && alignment < -0.68f && _clips != null && _clips.TurnBack != null)
            {
                EnterTurnBack(dir);
                return;
            }

            _runHeldTime += dt;
            RotateToward(dir, dt);
            _planarVelocity = Vector3.Lerp(_planarVelocity, dir * _runSpeed, 1f - Mathf.Exp(-14f * dt));
        }

        private void UpdateRunStop(float dt, Vector3 dir, bool hasMove, bool walkMod, bool evade, bool attack, bool ex)
        {
            _planarVelocity = Vector3.MoveTowards(_planarVelocity, Vector3.zero, 15f * dt);
            _runHeldTime = 0f;

            if (ex) { BeginExSpecial(dir); return; }
            if (evade && _evadeCooldown <= 0f) { BeginEvade(dir, hasMove); return; }
            if (attack) { BeginNormalAttack(0, dir); return; }
            if (hasMove && _stateTime >= 0.10f)
            {
                if (walkMod) EnterWalk();
                else EnterRun();
                return;
            }

            if (IsActiveClipDone(0.75f) || _stateTime >= 0.65f)
                EnterIdle(0.18f);
        }

        private void UpdateTurnBack(float dt, Vector3 dir, bool hasMove, bool evade, bool attack, bool ex)
        {
            _planarVelocity = Vector3.MoveTowards(_planarVelocity, Vector3.zero, 18f * dt);
            _runHeldTime = 0f;

            if (ex) { BeginExSpecial(dir); return; }
            if (evade && _evadeCooldown <= 0f) { BeginEvade(dir, hasMove); return; }
            if (attack) { BeginNormalAttack(0, dir); return; }

            if (hasMove && _stateTime >= 0.14f)
                RotateToward(dir, dt, 1.35f);

            if (_stateTime >= 0.34f || IsActiveClipDone(0.55f))
            {
                if (hasMove) EnterRun();
                else EnterIdle(0.16f);
            }
        }

        private void UpdateEvade(float dt, Vector3 dir, bool hasMove, bool attack, bool ex)
        {
            float decay = _stateTime < 0.22f ? 6f : 26f;
            _planarVelocity = Vector3.MoveTowards(_planarVelocity, Vector3.zero, decay * dt);

            if (ex && _stateTime >= 0.12f) { BeginExSpecial(dir); return; }
            if (attack && _stateTime >= 0.10f)
            {
                BeginRushAttack(dir);
                return;
            }

            if (_stateTime >= 0.36f)
            {
                if (hasMove) EnterRun();
                else EnterIdle(0.16f);
            }
        }

        private void UpdateAttack(float dt, Vector3 dir, bool hasMove, bool evade, bool attack, bool ex)
        {
            // Forward attack lunge only during the early strike frames
            float lunge = _stateTime < 0.20f ? _attackLungeSpeed : 0f;
            _planarVelocity = Vector3.Lerp(_planarVelocity, transform.forward * lunge, 1f - Mathf.Exp(-14f * dt));

            if (ex && _stateTime >= 0.18f) { BeginExSpecial(dir); return; }
            if (evade && _evadeCooldown <= 0f && _stateTime >= 0.12f) { BeginEvade(dir, hasMove); return; }

            // Buffer next combo click
            if (attack && !_attackIsRush && _comboIndex < 3 && _stateTime >= 0.14f)
                _comboBuffered = true;

            float cancelNorm = _attackIsRush ? 0.58f : (_comboIndex == 3 ? 0.72f : 0.48f);
            float clipNorm = GetActiveNormalizedTime();

            // Chain into next combo hit cleanly when buffered
            if (_comboBuffered && !_attackIsRush && _comboIndex < 3 && clipNorm >= cancelNorm)
            {
                BeginNormalAttack(_comboIndex + 1, dir);
                return;
            }

            // Allow early movement cancel after strike follow-through
            if (hasMove && clipNorm >= 0.74f)
            {
                EnterRun();
                return;
            }

            // Transition smoothly into matching _End recovery clip
            if (clipNorm >= 0.94f)
            {
                AnimationClip endClip = _attackIsRush
                    ? (_clips != null ? _clips.AttackRushEnd : null)
                    : GetNormalEndClip(_comboIndex);

                if (endClip != null)
                    EnterAttackRecovery(endClip);
                else
                    EnterIdle(0.16f);
            }
        }

        private void UpdateAttackRecovery(float dt, Vector3 dir, bool hasMove, bool walkMod, bool evade, bool attack, bool ex)
        {
            _planarVelocity = Vector3.MoveTowards(_planarVelocity, Vector3.zero, 20f * dt);

            if (ex) { BeginExSpecial(dir); return; }
            if (evade && _evadeCooldown <= 0f) { BeginEvade(dir, hasMove); return; }
            if (attack)
            {
                int nextIdx = (!_attackIsRush && _comboIndex < 3 && _stateTime < 0.35f) ? _comboIndex + 1 : 0;
                BeginNormalAttack(nextIdx, dir);
                return;
            }
            if (hasMove && _stateTime >= 0.08f)
            {
                if (walkMod) EnterWalk();
                else EnterRun();
                return;
            }

            if (GetActiveNormalizedTime() >= 0.92f)
                EnterIdle(0.18f);
        }

        private void UpdateExSpecial(float dt, Vector3 dir, bool hasMove, bool evade)
        {
            float lunge = _stateTime < 0.25f ? 3.5f : 0f;
            _planarVelocity = Vector3.Lerp(_planarVelocity, transform.forward * lunge, 1f - Mathf.Exp(-12f * dt));

            if (evade && _evadeCooldown <= 0f && _stateTime >= 0.35f) { BeginEvade(dir, hasMove); return; }
            if (hasMove && GetActiveNormalizedTime() >= 0.78f) { EnterRun(); return; }

            if (GetActiveNormalizedTime() >= 0.94f)
            {
                if (_clips != null && _clips.AttackExSpecialEnd != null)
                    EnterAttackRecovery(_clips.AttackExSpecialEnd);
                else
                    EnterIdle(0.18f);
            }
        }

        // --- R-Key Cinematic Ultimate Sequence ---

        private void BeginUltimate()
        {
            _state = CombatState.UltimateStart;
            _stateTime = 0f;
            _planarVelocity = Vector3.zero;
            _comboBuffered = false;

            var startClip = _clips != null ? _clips.UltimateStart : null;
            float introDur = startClip != null ? Mathf.Min(startClip.length, 1.55f) : 1.3f;

            PlayBody(startClip, 0.08f, "终结技 · 起手过场");
            PlayFacial(_clips != null ? _clips.FacialSpecial : null, 0.1f);
            _cameraRig?.BeginUltimateIntro(introDur);
            CutsceneChanged?.Invoke(true, "终结技 · 薇薇安");
            NotifyStatus("终结技过场");
        }

        private void UpdateUltimateStart(float dt)
        {
            _planarVelocity = Vector3.zero;
            float norm = GetActiveNormalizedTime();
            // Advance into the main Ultimate strike smoothly
            if (norm >= 0.85f || _stateTime >= 1.55f)
            {
                _state = CombatState.UltimateMain;
                _stateTime = 0f;
                var mainClip = _clips != null ? _clips.UltimateMain : null;
                float mainDur = mainClip != null ? Mathf.Min(mainClip.length, 2.3f) : 1.8f;

                PlayBody(mainClip, 0.08f, "终结技 · 释放");
                PlayFacial(_clips != null ? _clips.FacialFocus : null, 0.08f);
                _cameraRig?.TransitionUltimateToAction(mainDur);
                NotifyStatus("终结技释放");
            }
        }

        private void UpdateUltimateMain(float dt)
        {
            float lunge = _stateTime < 0.35f ? 2.8f : 0f;
            _planarVelocity = Vector3.Lerp(_planarVelocity, transform.forward * lunge, 1f - Mathf.Exp(-10f * dt));

            if (GetActiveNormalizedTime() >= 0.88f || _stateTime >= 2.5f)
            {
                _state = CombatState.UltimateEnd;
                _stateTime = 0f;
                EndUltimateEffects();
                PlayBody(_clips != null ? _clips.UltimateEnd : null, 0.12f, "终结技 · 收招");
                PlayFacial(_clips != null ? _clips.FacialHappy : null, 0.15f);
                NotifyStatus("终结技收招");
            }
        }

        private void UpdateUltimateEnd(float dt, Vector3 dir, bool hasMove, bool evade, bool attack)
        {
            _planarVelocity = Vector3.MoveTowards(_planarVelocity, Vector3.zero, 16f * dt);

            if (evade && _evadeCooldown <= 0f && _stateTime >= 0.25f) { BeginEvade(dir, hasMove); return; }
            if (attack && _stateTime >= 0.35f) { BeginNormalAttack(0, dir); return; }
            if (hasMove && _stateTime >= 0.35f) { EnterRun(); return; }

            if (GetActiveNormalizedTime() >= 0.90f)
                EnterIdle(0.18f);
        }

        private void EndUltimateEffects()
        {
            _cameraRig?.EndUltimateCutscene();
            CutsceneChanged?.Invoke(false, null);
        }

        // --- State Entries ---

        private void EnterIdle(float fade)
        {
            _state = CombatState.Idle;
            _stateTime = 0f;
            _comboBuffered = false;
            PlayBody(_clips != null ? _clips.IdleLoop : null, fade, "待机 (Idle_Loop)");
            PlayFacial(_clips != null ? _clips.FacialIdle : null, 0.15f);
            NotifyStatus("待机");
        }

        private void EnterWalk()
        {
            _state = CombatState.Walk;
            _stateTime = 0f;
            PlayBody(_clips != null ? _clips.WalkLoop : null, 0.16f, "慢走 (Walk_Loop)");
            NotifyStatus("慢走");
        }

        private void EnterRun()
        {
            _state = CombatState.Run;
            _stateTime = 0f;
            PlayBody(_clips != null ? _clips.RunLoop : null, 0.14f, "奔跑 (Run_Loop)");
            PlayFacial(_clips != null ? _clips.FacialIdle : null, 0.15f);
            NotifyStatus("奔跑");
        }

        private void EnterRunStop()
        {
            _state = CombatState.RunStop;
            _stateTime = 0f;
            PlayBody(_clips != null ? _clips.RunEnd : null, 0.10f, "急停 (Run_End)");
            NotifyStatus("急停");
        }

        private void EnterTurnBack(Vector3 targetDir)
        {
            _state = CombatState.TurnBack;
            _stateTime = 0f;
            _planarVelocity *= 0.45f;
            PlayBody(_clips != null ? _clips.TurnBack : null, 0.08f, "折返急转 (TurnBack)");
            NotifyStatus("折返");
        }

        private void BeginEvade(Vector3 dir, bool hasMove)
        {
            _state = CombatState.Evade;
            _stateTime = 0f;
            _evadeCooldown = 0.42f;
            _comboBuffered = false;

            if (hasMove)
            {
                transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
                _planarVelocity = dir * _evadeSpeed;
                PlayBody(_clips != null ? _clips.EvadeFront : null, 0.06f, "前冲闪避 (Evade_Front)");
                NotifyStatus("冲刺闪避");
            }
            else
            {
                _planarVelocity = -transform.forward * (_evadeSpeed * 0.8f);
                PlayBody(_clips != null ? _clips.EvadeBack : null, 0.06f, "后撤闪避 (Evade_Back)");
                NotifyStatus("后撤闪避");
            }
            _cameraRig?.AddShake(0.14f);
        }

        private void BeginNormalAttack(int comboIndex, Vector3 dir)
        {
            _state = CombatState.Attack;
            _stateTime = 0f;
            _attackIsRush = false;
            _comboIndex = Mathf.Clamp(comboIndex, 0, 3);
            _comboBuffered = false;

            if (dir.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(dir, Vector3.up);

            _attackLungeSpeed = _comboIndex == 3 ? 4.8f : 3.2f;
            AnimationClip clip = _clips != null && _clips.AttackNormal != null && _comboIndex < _clips.AttackNormal.Length
                ? _clips.AttackNormal[_comboIndex]
                : null;

            PlayBody(clip, 0.08f, $"普攻 {_comboIndex + 1} 段 (Normal_0{_comboIndex + 1})");
            PlayFacial(_clips != null ? _clips.FacialFocus : null, 0.10f);
            _cameraRig?.AddShake(_comboIndex == 3 ? 0.28f : 0.12f);
            NotifyStatus($"连击 × {_comboIndex + 1}");
        }

        private void BeginRushAttack(Vector3 dir)
        {
            _state = CombatState.Attack;
            _stateTime = 0f;
            _attackIsRush = true;
            _comboIndex = 0;
            _comboBuffered = false;

            if (dir.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(dir, Vector3.up);

            _attackLungeSpeed = 6.2f;
            PlayBody(_clips != null ? _clips.AttackRush : null, 0.07f, "冲刺攻击 (Attack_Rush)");
            PlayFacial(_clips != null ? _clips.FacialFocus : null, 0.10f);
            _cameraRig?.AddShake(0.24f);
            NotifyStatus("冲刺攻击");
        }

        private void EnterAttackRecovery(AnimationClip endClip)
        {
            _state = CombatState.AttackRecovery;
            _stateTime = 0f;
            PlayBody(endClip, 0.10f, "收招 (" + endClip.name.Replace("Avatar_Female_Size02_Vivian_Ani_", "") + ")");
            NotifyStatus("收招");
        }

        private void BeginExSpecial(Vector3 dir)
        {
            _state = CombatState.ExSpecial;
            _stateTime = 0f;
            _comboBuffered = false;
            if (dir.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(dir, Vector3.up);

            PlayBody(_clips != null ? _clips.AttackExSpecial : null, 0.08f, "强化特殊技 (ExSpecial)");
            PlayFacial(_clips != null ? _clips.FacialSpecial : null, 0.10f);
            _cameraRig?.AddShake(0.32f);
            NotifyStatus("强化特殊技");
        }

        // --- Animancer Helpers ---

        private void PlayBody(AnimationClip clip, float fade, string label)
        {
            _activeClipLabel = label;
            if (_animancer == null || clip == null)
                return;

            var layer = _animancer.Layers[0];
            _activeBodyState = fade <= 0.001f
                ? layer.Play(clip)
                : layer.Play(clip, fade, FadeMode.FromStart);
        }

        private void PlayFacial(AnimationClip clip, float fade)
        {
            if (_animancer == null || clip == null)
                return;

            var layer = _animancer.Layers[1];
            if (fade <= 0.001f)
                layer.Play(clip);
            else
                layer.Play(clip, fade, FadeMode.FromStart);
        }

        private float GetActiveNormalizedTime()
        {
            if (_activeBodyState == null || _activeBodyState.Duration <= 0.001f)
                return 1f;
            return _activeBodyState.NormalizedTime;
        }

        private bool IsActiveClipDone(float threshold = 0.92f) => GetActiveNormalizedTime() >= threshold;

        private AnimationClip GetNormalEndClip(int idx)
        {
            if (_clips == null || _clips.AttackNormalEnd == null || idx < 0 || idx >= _clips.AttackNormalEnd.Length)
                return null;
            return _clips.AttackNormalEnd[idx];
        }

        private void NotifyStatus(string stateTitle)
        {
            StatusChanged?.Invoke(stateTitle, ComboStep, _activeClipLabel);
        }
    }
}
