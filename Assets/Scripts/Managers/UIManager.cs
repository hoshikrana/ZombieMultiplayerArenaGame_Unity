using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class UIManager : MonoBehaviour
{
    public static UIManager Instance 
    {
        get 
        {
            if (RoundManager.Instance == null) return null;
            // FIX: Explicitly using UnityEngine.Object
            var all = UnityEngine.Object.FindObjectsByType<UIManager>(FindObjectsSortMode.None);
            foreach (var ui in all)
            {
                if (ui.gameObject.scene == RoundManager.Instance.gameObject.scene) return ui;
            }
            return all.Length > 0 ? all[0] : null;
        }
    }

    [Header("UI Elements")]
    public Slider healthBar;
    public TextMeshProUGUI ammoText;
    public TextMeshProUGUI killsText;
    public GameObject hitMarker; 

    private int totalKills = 0;

    public void UpdateHealth(float currentHealth, float maxHealth)
    {
        if (healthBar != null) healthBar.value = currentHealth / maxHealth;
    }

    public void UpdateAmmo(int current, int max)
    {
        if (ammoText != null) ammoText.text = $"AMMO: {current} / {max}";
    }

    public void AddKill()
    {
        totalKills++;
        if (killsText != null) killsText.text = $"KILLS: {totalKills}";
    }

    public void ShowHitMarker()
    {
        if (hitMarker != null)
        {
            hitMarker.SetActive(true);
            CancelInvoke(nameof(HideHitMarker)); 
            Invoke(nameof(HideHitMarker), 0.15f); 
        }
    }

    void HideHitMarker()
    {
        if (hitMarker != null) hitMarker.SetActive(false);
    }
}