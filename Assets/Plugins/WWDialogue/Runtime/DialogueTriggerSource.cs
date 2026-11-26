using UnityEngine;

namespace WWDialogue
{
    [DisallowMultipleComponent]
    [AddComponentMenu("WWDialogue/Dialogue Trigger Source")]
    public sealed class DialogueTriggerSource : MonoBehaviour
    {
        [SerializeField] private DialogueSceneController _controller;
        [SerializeField] private DialogueActor _actor;
        [SerializeField] private bool _clickToTalk = true;
        [SerializeField] private bool _triggerOnApproach;
        [SerializeField] private string _eventKey;

        private DialogueActor Actor => _actor ? _actor : GetComponentInParent<DialogueActor>();

        public void Interact()
        {
            if (isActiveAndEnabled && _controller)
            {
                _controller.Interact(Actor);
            }
        }

        public void TriggerEvent()
        {
            if (isActiveAndEnabled && _controller)
            {
                _controller.TriggerEvent(_eventKey, Actor);
            }
        }

        private void OnMouseDown()
        {
            if (_clickToTalk)
            {
                Interact();
            }
        }

        private void OnTriggerEnter(Collider other) => TryApproach(other);

        private void OnTriggerEnter2D(Collider2D other) => TryApproach(other);

        private void TryApproach(Component other)
        {
            if (isActiveAndEnabled && _triggerOnApproach && _controller && _controller.Player
                && other.GetComponentInParent<DialogueActor>() == _controller.Player)
            {
                _controller.Interact(Actor, DialogueTrigger.Proximity);
            }
        }
    }
}
