namespace Realm.Maps;

using System;
using System.Numerics;
using Realm.Ecs;
using Realm.MapAPI;

public partial class MapScript
{
    private const float AbilityEffectMinScale = 0.4f;
    private const float AbilityImpactMinSeconds = 0.35f;
    private const float TelegraphRingWidth = 0.25f;
    private const int TelegraphRingSegments = 32;
    private const float PassiveFlashSeconds = 0.5f;
    private const float PassiveFlashExtent = 1.3f;
    private const float PassiveFlashHeight = 1.6f;
    private const float MoltenSkinFlashCooldownSeconds = 1.5f;

    private const string AshLanceSound = "fireball.raud";
    private const string SlagHookSound = "chain_link_rattle.raud";
    private const string EmberstepSound = "blade_slash_whoosh.raud";
    private const string QuakePalmSound = "earthquake_shock_thud.raud";
    private const string SlagBloomSound = "fireball_blast_roar.raud";
    private const string AnvilFistSound = "mace_impact_heavy.raud";
    private const string SlagRampartSound = "wall_mortar_crumble.raud";
    private const string CinderChainSound = "chain_lightning.raud";
    private const string VentRideSound = "earthquake_thump_rumble.raud";
    private const string CinderMendSound = "healing_glow_pulse.raud";
    private const string AshVeilSound = "forest_wind_rustle.raud";
    private const string MoltenPlateSound = "armor_jingle_metal.raud";
    private const string GraveAnchorSound = "chainmail_chafe_rattle.raud";
    private const string SearingBrandSound = "burning_torch_crackle.raud";
    private const string EmberRecallSound = "holy_light_beam.raud";
    private const string AnvilFromHeavenSound = "earthquake_shock_impact.raud";
    private const string SlagTideSound = "rocky_ground_crack.raud";
    private const string PitAnswersSound = "petrify_stone_crack.raud";
    private const string ColossusSound = "battle_shout_roar.raud";
    private const string CalderaBreakSound = "hammer_crush_stone.raud";
    private const string EmberShoveSound = "hammer_swing_whoosh.raud";

    private const string AshenVitalitySound = "healing_glow_pulse.raud";
    private const string MoltenSkinSound = "armor_jingle_metal.raud";
    private const string SparkstrideSound = "blade_slash_whoosh.raud";

    private void PlayAbilityVfx(WarlockPlayerState state, string id, Vector3 target)
    {
        if (!state.Hero.IsValid || state.Hero.IsDead) return;

        Vector3 hero = state.Hero.Position;
        float yaw = YawDegrees(hero, target);

        // Slag Bloom, Anvil From Heaven and Ember Shove land after a delay, so their sound is played with the hit.
        switch (id)
        {
            case "cinder_ash_lance":
            {
                Vector3 at = Vector3.Lerp(hero, target, 0.55f);
                SpawnImpact(VfxIds.AshLance, at, 0.5f, 2.4f, 0.35f);
                PlaySound(AshLanceSound, at);
                break;
            }
            case "cinder_hook_of_slag":
                SpawnImpact(VfxIds.SlagHook, target, 0.9f, 1.8f, 0.4f);
                PlaySound(SlagHookSound, target);
                break;
            case "cinder_emberstep":
                SpawnFloorMark(VfxIds.EmberstepTrail, target, 1.4f, 1.5f, yaw);
                PlaySound(EmberstepSound, target);
                break;
            case "cinder_quake_palm":
                SpawnImpact(VfxIds.QuakePalm, target, 1.6f, 1.4f, 0.5f);
                PlaySound(QuakePalmSound, target);
                break;
            case "cinder_slag_bloom":
                SpawnFloorMark(VfxIds.SlagBloom, target, 1.5f, 0.9f, yaw);
                break;
            case "cinder_anvil_fist":
                SpawnImpact(VfxIds.AnvilFist, target, 1.1f, 1.8f, 0.35f);
                PlaySound(AnvilFistSound, target);
                break;
            case "cinder_slag_rampart":
            {
                Vector3 at = Vector3.Lerp(hero, target, 0.5f);
                PlaySound(SlagRampartSound, at);
                break;
            }
            case "cinder_cinder_chain":
                SpawnImpact(VfxIds.CinderChain, target, 1.8f, 1.2f, 0.6f);
                PlaySound(CinderChainSound, target);
                break;
            case "cinder_vent_ride":
                SpawnImpact(VfxIds.VentRide, hero, 1.6f, 2.4f, 0.8f);
                PlaySound(VentRideSound, hero);
                break;
            case "cinder_cinder_mend":
                SpawnImpact(VfxIds.CinderMend, hero, 1.5f, 1.5f, 0.8f);
                PlaySound(CinderMendSound, hero);
                break;
            case "cinder_ash_veil":
                PlaySound(AshVeilSound, hero);
                break;
            case "cinder_molten_plate":
                PlaySound(MoltenPlateSound, hero);
                break;
            case "cinder_grave_anchor":
                PlaySound(GraveAnchorSound, hero);
                break;
            case "cinder_searing_brand":
                SpawnFloorMark(VfxIds.SearingBrand, target, 1.4f, 3f, yaw);
                PlaySound(SearingBrandSound, target);
                break;
            case "cinder_ember_recall":
                PlaySound(EmberRecallSound, hero);
                break;
            case "cinder_slag_tide":
            {
                Vector3 at = Vector3.Lerp(hero, target, 0.55f);
                SpawnFloorMark(VfxIds.SlagTide, at, 2.4f, 1.2f, yaw);
                PlaySound(SlagTideSound, at);
                break;
            }
            case "cinder_pit_answers":
                SpawnFloorMark(VfxIds.PitAnswers, target, 1.6f, 0.8f, yaw);
                PlaySound(PitAnswersSound, target);
                break;
            case "cinder_colossus_of_slag":
                SpawnImpact(VfxIds.ColossusOfSlag, hero, 1.9f, 2.6f, 1f);
                PlaySound(ColossusSound, hero);
                break;
            case "cinder_caldera_break":
                SpawnImpact(VfxIds.CalderaBreak, target, 2.2f, 2.6f, 1.5f);
                PlaySound(CalderaBreakSound, target);
                break;
            case "cinder_ember_shove":
                SpawnImpact(VfxIds.QuakePalm, target, 1.4f, 1.2f, 0.9f);
                break;
        }
    }

    private void PlayPassiveVfx(WarlockPlayerState state, int option)
    {
        switch (option)
        {
            case PassiveAshenVitality:
                PlayPassiveFlash(state, VfxIds.CinderMend, AshenVitalitySound);
                break;
            case PassiveMoltenSkin:
                PlayPassiveFlash(state, VfxIds.MoltenPlate, MoltenSkinSound);
                break;
            case PassiveSparkstride:
                PlayPassiveFlash(state, VfxIds.EmberstepTrail, SparkstrideSound);
                break;
        }
    }

    private void PlayPassiveFlash(WarlockPlayerState state, string vfxId, string soundId)
    {
        if (!state.Hero.IsValid || state.Hero.IsDead) return;

        Vector3 at = state.Hero.Position;
        SpawnImpact(vfxId, at, PassiveFlashExtent, PassiveFlashHeight, PassiveFlashSeconds);
        PlaySound(soundId, at);
    }

    private void SpawnImpact(string vfxId, Vector3 position, float radius, float height, float seconds) =>
        _api.SpawnWorldVfx(
            vfxId,
            position,
            new Vector3(MathF.Max(radius, AbilityEffectMinScale) * 2f, height, MathF.Max(radius, AbilityEffectMinScale) * 2f),
            0f,
            MathF.Max(seconds, AbilityImpactMinSeconds));

    private void SpawnFloorMark(string vfxId, Vector3 position, float radius, float seconds, float yawDegrees) =>
        _api.SpawnGroundDecal(vfxId, position, new Vector3(radius * 2f, 1f, radius * 2f), yawDegrees, seconds);

    private void PlaySound(string soundId, Vector3 position) => _api.PlaySoundAt(soundId, position);

    private void DrawLineTelegraph(Vector3 from, Vector3 to, float width, float seconds, Vector3 color) =>
        _api.DrawCastTelegraph(CastTelegraphShape.Line, from, to, width, seconds, color);

    private void DrawCircleTelegraph(Vector3 center, float radius, float seconds, Vector3 color) =>
        _api.DrawCastTelegraph(CastTelegraphShape.Circle, center, center, radius, seconds, color);

    private static float YawDegrees(Vector3 from, Vector3 to)
    {
        float dx = to.X - from.X;
        float dz = to.Z - from.Z;
        if (MathF.Abs(dx) < 0.001f && MathF.Abs(dz) < 0.001f) return 0f;

        return MathF.Atan2(dx, dz) * (180f / MathF.PI);
    }
}
