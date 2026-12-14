namespace Realm.Maps;

using System;
using System.Numerics;
using Realm.Ecs;
using Realm.MapAPI;

public partial class MapScript
{
    private const float BaseMaxHealth = 180f;
    private const float BaseMaxMana = 120f;
    private const float BaseDamage = 12f;
    private const float BaseArmor = 2f;
    private const float BaseSpeed = 8.5f;
    private const float BaseManaRegen = 2f;
    private const float LastEmberBonusDamage = 12f;
    private const float LastEmberBonusPower = 0.1f;
    private const float LastEmberDecayPerSecond = 0.01f;

    private void ApplyHeroStats(int slot, bool force)
    {
        WarlockPlayerState? state = StateOf(slot);
        if (state == null) return;
        if (!state.Hero.IsValid || state.Hero.IsDead) return;

        UnitId hero = state.Hero;

        float maxHealth = BaseMaxHealth;
        if (state.Items[ItemSlagplate]) maxHealth += 140f;
        if (state.HasPassive(PassiveAshenVitality)) maxHealth *= 1.25f;
        if (_matchSeconds <= state.ColossusUntil) maxHealth *= 1.4f;
        if (state.ShieldAmount > 0f && _matchSeconds <= state.ShieldUntil) maxHealth += state.ShieldAmount;

        float maxMana = BaseMaxMana;
        if (state.Items[ItemPactFocus]) maxMana += 30f;
        if (state.Items[ItemCrucibleOrb]) maxMana += 10f;

        float damage = BaseDamage;
        if (state.Items[ItemEmberEdge]) damage += 12f;
        if (state.HasPassive(PassiveLastEmber)) damage += LastEmberBonusDamage;

        float armor = BaseArmor;
        if (state.Items[ItemSlagplate]) armor += 3f;
        if (state.Items[ItemWardRing]) armor += 4f;
        if (state.HasPassive(PassiveMoltenSkin)) armor += 2f;
        if (_matchSeconds <= state.VeilUntil) armor += 6f;

        float speed = BaseSpeed;
        if (state.Items[ItemBoots]) speed += 0.7f;
        if (state.HasPassive(PassiveSparkstride)) speed += 1.0f;
        if (_matchSeconds <= state.VeilUntil) speed += 1.5f;
        if (state.SlowPercent > 0f) speed *= 1f - Math.Clamp(state.SlowPercent, 0f, 0.6f);

        float manaRegen = BaseManaRegen;
        if (state.Items[ItemPactFocus]) manaRegen += 1.5f;
        if (state.HasPassive(PassiveSparkstride)) manaRegen += 0.6f;

        float scale = _matchSeconds <= state.ColossusUntil ? 1.35f : 1f;

        float missing = state.AppliedMaxHealth > 0f ? MathF.Max(0f, state.AppliedMaxHealth - hero.Health) : 0f;
        float currentMana = hero.Mana;
        state.AppliedMaxHealth = maxHealth;

        _api.SetUnitMaxHealth(hero, maxHealth);
        _api.SetUnitHealth(hero, Math.Clamp(maxHealth - missing, 1f, maxHealth));
        _api.SetUnitMaxMana(hero, maxMana);
        _api.SetUnitMana(hero, MathF.Min(currentMana, maxMana));
        _api.SetUnitManaRegen(hero, manaRegen);
        _api.SetUnitDamage(hero, damage);
        _api.SetUnitArmor(hero, armor);
        _api.SetUnitSpeed(hero, speed);
        _api.SetUnitScale(hero, scale);
        _api.SetUnitRange(hero, 6f);
        _api.SetUnitAttackSpeed(hero, 1.1f);
    }
}
