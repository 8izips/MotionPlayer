using UnityEngine;
using UnityEngine.Playables;

public partial class MotionPlayer : MotionPlayerBase
{
    bool _statesInitialized = false;

    bool _sequencePlaying;
    bool _sequenceLoop;
    int _sequenceVersion;

    int FindSequenceStateIndex(int startIndex)
    {
        for (int i = startIndex; i < StateCount; i++) {
            AnimationState state = _states[i];
            if (state != null && state.IsPlayable && state.duration > 0.0f)
                return i;
        }

        return -1;
    }

    void PlaySequenceState(int index, AnimationState previous = null)
    {
        PlayState(index, true, false);
        AnimationState current = _states[index];
        current.clipPlayable.SetDone(false);

        if (previous == null || previous == current || sequenceFadeTime <= 0f)
            return;

        float fadeTime = sequenceFadeTime;
        if (current.speed != 0f)
            fadeTime = Mathf.Min(fadeTime, current.duration / Mathf.Abs(current.speed));

        // PlayState paused the outgoing clip. Keep its last pose in the mixer while the next clip plays.
        previous.SetWeight(1f);
        previous.SetFade(0f, fadeTime);
        current.SetWeight(0f);
        current.SetFade(1f, fadeTime);
    }

    bool HasSequenceStateEnded(AnimationState state)
    {
        // Looping clips advance after one cycle; a zero speed waits for playback to resume.
        if (state.speed > 0.0f)
            return state.time >= state.duration;
        if (state.speed < 0.0f)
            return state.time <= 0.0f;
        return false;
    }

    void AdvanceSequence(int index, AnimationState state)
    {
        int version = _sequenceVersion;
        state.TryInvokeEndCallback();

        // End callbacks may interrupt or replace the sequence.
        if (!_sequencePlaying || _sequenceVersion != version)
            return;

        int next = FindSequenceStateIndex(index + 1);
        if (next < 0 && _sequenceLoop)
            next = FindSequenceStateIndex(0);

        if (next >= 0) {
            PlaySequenceState(next, state);
            return;
        }

        CancelSequence();
        state.SetStateTime(state.speed < 0.0f ? 0.0f : state.duration);
        if (deactivateOnEnd)
            gameObject.SetActive(false);
        else
            base.Pause();
    }

    protected override void OnPlayOnAwake()
    {
        if (playSequence)
            PlaySequence(loopSequence);
        else
            base.OnPlayOnAwake();
    }

    public override void Init()
    {
        if (_statesInitialized && _initialized && _graph.IsValid() && _playable != null)
            return;

        CancelSequence();
        base.Init();
        CreateAnimationPlayableOutput();
        _InitStates();
        _statesInitialized = true;
    }

    void OnValidate()
    {
        if (Application.isPlaying)
            return;

        if (_states == null || _states.Length == 0)
            _states = new AnimationState[1];

        for (int i = 0; i < _states.Length; i++) {
            if (_states[i] == null)
                _states[i] = new AnimationState();
        }

        if (string.IsNullOrEmpty(_states[0].name))
            _states[0].name = "Default";
    }

    protected override void Tick(float elapsedTime)
    {
        if (!_statesInitialized || !_graph.IsValid() || _states == null)
            return;

        for (int i = 0; i < _states.Length; i++) {
            AnimationState state = _states[i];
            if (state == null || !state.IsPlayable)
                continue;

            if (state.fading) {
                float weight = Mathf.MoveTowards(state.weight, state.targetWeight, state.fadeSpeed * elapsedTime);
                state.SetWeight(weight);

                if (Mathf.Approximately(state.weight, state.targetWeight)) {
                    state.SetWeight(state.targetWeight);
                    state.ResetFade();

                    if (Mathf.Approximately(state.weight, 0.0f)) {
                        state.SetEnable(false);
                        state.SetStateTime(0.0f);
                    }
                }
            }

            if (!state.enable)
                continue;

            state.time = (float)state.clipPlayable.GetTime();
            if (_sequencePlaying && i == CurStateIndex) {
                if (HasSequenceStateEnded(state)) {
                    AdvanceSequence(i, state);
                    return;
                }

                continue;
            }

            if (state.TryInvokeEndCallback() && deactivateOnEnd && i == CurStateIndex) {
                gameObject.SetActive(false);
                return;
            }
        }
    }

    protected override void OnStopped()
    {
        CancelSequence();
        if (_states == null)
            return;

        for (int i = 0; i < _states.Length; i++) {
            AnimationState state = _states[i];
            if (state == null || !state.IsPlayable)
                continue;
            state.ResetFade();
            state.SetStateTime(state.GetPlaybackStartTime());
        }
    }
}
