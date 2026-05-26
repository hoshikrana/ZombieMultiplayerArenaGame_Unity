using UnityEngine;

[CreateAssetMenu(fileName = "New Weapon", menuName = "Weapons/Weapon Config")]
public class WeaponConfig : ScriptableObject
{
    [Header("Weapon Identity")]
    public string weaponName = "Assault Rifle";

    [Header("Combat Stats")]
    public float damage = 25f;
    public float fireRate = 0.2f; 
    public float weaponRange = 100f;
}