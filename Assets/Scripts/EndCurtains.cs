using System;
using System.Security.Cryptography.X509Certificates;
using NUnit.Framework;
using Unity.VisualScripting;
using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using UnityEngine.Events;


public class EndCurtains : MonoBehaviour
{
    /* public enum CurtainMode
    {
        Full,
        Death,
        Pause
    } */

    // Curtain Parts
    [SerializeField] private GameObject top;
    [SerializeField] private GameObject left;
    [SerializeField] private GameObject right;
    [SerializeField] private GameObject topLeft;
    [SerializeField] private GameObject topRight;
    [SerializeField] private GameObject endAnimation;

    public UnityEvent onEnd;

    [SerializeField] private Animator animator;

    // State tracking
    [SerializeField] private bool isOpen = false;
    //[SerializeField] private CurtainMode curtainMode = CurtainMode.Full;

    private void Start()
    {
        
    }

    public void setOpen()
    {
        // Called by animation event in the curtain open and closing animations
        isOpen = !isOpen;
        animator.SetBool("isOpen", isOpen);
        endAnimation.SetActive(true);
    }

    public void finishAnimation()
    {
        onEnd.Invoke();
    }

    public void CallCurtainOpenSFX()
    {
        AudioController.Instance.PlayCurtainOpenSFX();
    }
    
    public void CallCurtainCloseSFX()
    {
        AudioController.Instance.PlayCurtainCloseSFX();
    }


}
