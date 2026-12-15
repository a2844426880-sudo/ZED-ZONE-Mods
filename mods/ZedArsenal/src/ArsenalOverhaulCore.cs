using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace ZedArsenal
{
    internal static class ArsenalOverhaulCore
    {
        private readonly struct GunSpec
        {
            public readonly int Id;
            public readonly float? Damage;
            public readonly float? Interval;
            public readonly float? Range;
            public readonly float? Noise;
            public readonly float? Angle;
            public readonly float? Recoil;
            public readonly float? Reload;
            public readonly float? Hp;
            public readonly float? MoveSpeed;
            public readonly float? TempPerShot;
            public readonly int? DefaultMagId;
            public readonly int? MagSize;
            public readonly int? SizeX;
            public readonly int? SizeY;
            public readonly WeaponSlotSize? SlotSize;
            public readonly ItemAttr_RangedWeapon.ActionType? ActionType;
            public readonly bool[] PartModifiable;
            public readonly float? RepairKitCount;
            public readonly float? BulletSpeed;
            public readonly float? BulletForce;
            public readonly bool? AmmoPlusOne;
            public readonly float? Price;

            public GunSpec(
                int id,
                float? damage = null,
                float? interval = null,
                float? range = null,
                float? noise = null,
                float? angle = null,
                float? recoil = null,
                float? reload = null,
                float? hp = null,
                float? moveSpeed = null,
                float? tempPerShot = null,
                int? defaultMagId = null,
                int? magSize = null,
                int? sizeX = null,
                int? sizeY = null,
                WeaponSlotSize? slotSize = null,
                ItemAttr_RangedWeapon.ActionType? actionType = null,
                bool[] partModifiable = null,
                float? repairKitCount = null,
                float? bulletSpeed = null,
                float? bulletForce = null,
                bool? ammoPlusOne = null,
                float? price = null)
            {
                Id = id;
                Damage = damage;
                Interval = interval;
                Range = range;
                Noise = noise;
                Angle = angle;
                Recoil = recoil;
                Reload = reload;
                Hp = hp;
                MoveSpeed = moveSpeed;
                TempPerShot = tempPerShot;
                DefaultMagId = defaultMagId;
                MagSize = magSize;
                SizeX = sizeX;
                SizeY = sizeY;
                SlotSize = slotSize;
                ActionType = actionType;
                PartModifiable = partModifiable;
                RepairKitCount = repairKitCount;
                BulletSpeed = bulletSpeed;
                BulletForce = bulletForce;
                AmmoPlusOne = ammoPlusOne;
                Price = price;
            }
        }

        private readonly struct PartSpec
        {
            public readonly int Id;
            public readonly float DamageFloat;
            public readonly float FireIntervalFloat;
            public readonly float SpeedFloat;
            public readonly float AccuracyFloat;
            public readonly float RecoilFloat;
            public readonly float NoiseFloat;
            public readonly float SightRangeFloat;
            public readonly float FiringDurability;
            public readonly int[] AmmoIds;

            public PartSpec(
                int id,
                float dmg,
                float interval,
                float speed,
                float acc,
                float recoil,
                float noise,
                float sightRange,
                float dur,
                int[] ammoIds = null)
            {
                Id = id;
                DamageFloat = dmg;
                FireIntervalFloat = interval;
                SpeedFloat = speed;
                AccuracyFloat = acc;
                RecoilFloat = recoil;
                NoiseFloat = noise;
                SightRangeFloat = sightRange;
                FiringDurability = dur;
                AmmoIds = ammoIds;
            }
        }

        private readonly struct RecipeSpec
        {
            public readonly int ItemId;
            public readonly CraftPlatform Platform;
            public readonly int OutputCount;
            public readonly float CraftMinutes;
            public readonly float IqReq;
            public readonly float CraftReq;
            public readonly RecipeData.CraftAudioClipType AudioType;
            public readonly (int id, float count)[] Ingredients;

            public RecipeSpec(
                int itemId,
                CraftPlatform platform,
                int outputCount,
                float craftMinutes,
                float iqReq,
                float craftReq,
                RecipeData.CraftAudioClipType audioType,
                params (int id, float count)[] ingredients)
            {
                ItemId = itemId;
                Platform = platform;
                OutputCount = outputCount;
                CraftMinutes = craftMinutes;
                IqReq = iqReq;
                CraftReq = craftReq;
                AudioType = audioType;
                Ingredients = ingredients;
            }
        }

        private static readonly HashSet<IntPtr> _overhauledWeaponPtrs = new HashSet<IntPtr>();
        private static readonly HashSet<IntPtr> _overhauledPartPtrs = new HashSet<IntPtr>();
        private static readonly HashSet<IntPtr> _overhauledAmmoMagPtrs = new HashSet<IntPtr>();
        private static readonly HashSet<(int itemId, CraftPlatform platform)> _appliedRecipeKeys = new HashSet<(int, CraftPlatform)>();
        private static readonly List<int> _autoUnlockItemIds = new List<int>();
        private static readonly HashSet<int> _autoUnlockItemSet = new HashSet<int>();

        private static readonly int[] ALL_FIREARM_AMMO_IDS = { 100, 101, 102, 103, 104, 105, 106, 107 };
        private static readonly int[] RIFLE_BARREL_AMMO_IDS = { 102, 104 };

        // 按枪械真实口径与枪管长短精细分级的穿甲等级 (penetrateTime) 与跳弹次数 (bounceTime)
        private static readonly Dictionary<int, (int penetrate, int bounce)> PENETRATION_SPECS = new Dictionary<int, (int penetrate, int bounce)>
        {
            // .22 LR：轻量小口径，无穿甲 (AP 0 -> 工厂机甲 25% 伤害，0 穿透敌躯)
            { 407, (0, 1) }, { 408, (0, 1) }, { 410, (0, 1) }, { 411, (0, 1) }, { 412, (0, 1) }, { 417, (0, 1) }, { 475, (0, 1) },
            // 9x19mm：通用手枪/冲锋枪弹，无穿甲 (AP 0)
            { 401, (0, 1) }, { 402, (0, 1) }, { 405, (0, 1) }, { 406, (0, 1) }, { 409, (0, 1) },
            { 413, (0, 1) }, { 414, (0, 1) }, { 416, (0, 1) }, { 418, (0, 1) }, { 474, (0, 1) },
            // .45 ACP：亚音速重弹头近战高停止力但易滞留体内，回调原版虚高 AP 1 -> AP 0 且无跳弹；德利尔长管精确微声保留 AP 1
            { 419, (0, 0) }, { 422, (0, 0) }, { 423, (0, 0) }, { 424, (0, 0) }, { 434, (1, 0) },
            // 5.56x45mm NATO：高速步枪弹 AP 1 (可穿 1 敌、对工厂机甲 50%)；476 极短自制手枪失速降至 AP 0
            { 403, (1, 1) }, { 404, (1, 1) }, { 420, (1, 1) }, { 421, (1, 1) }, { 471, (1, 1) }, { 476, (0, 1) },
            // 7.62x39mm & VSS：制式步枪/机枪 AP 2；鲁格M77 栓动高精度 AP 3；自制短粗管保持 AP 1
            { 430, (2, 1) }, { 432, (2, 1) }, { 433, (2, 1) }, { 415, (2, 0) }, { 431, (3, 1) }, { 472, (1, 1) }, { 477, (1, 1) },
            // .300 马格南：AP 3 (对工厂机甲 100%)，回调跳弹至 1；自制折膛降至 AP 2
            { 440, (3, 1) }, { 441, (3, 1) }, { 473, (2, 1) },
            // .50 BMG & 电磁轨道枪：手腕摧毁者短管保持 AP 3；GM6 山猫重狙克制设在 AP 4 (1.2x)；轨道枪高速钨芯弹丸 AP 5 (1.4x)
            { 446, (3, 0) }, { 445, (4, 1) }, { 465, (5, 0) },
            // 12号霰弹：铅粒群射，无穿甲 (AP 0)
            { 400, (0, 1) }, { 460, (0, 1) }, { 461, (0, 1) }, { 462, (0, 1) }, { 463, (0, 1) }, { 464, (0, 1) }, { 470, (0, 1) }, { 489, (0, 1) },
            // 气枪：.25 口径 AP 0；.50 重型气步枪 AP 1；.50 气手枪短管 AP 0
            { 491, (0, 0) }, { 493, (0, 0) }, { 494, (0, 0) }, { 497, (0, 0) }, { 495, (1, 0) }, { 496, (1, 0) }, { 498, (0, 0) }
        };

        internal static bool TryGetPenetrationSpec(int itemId, out int penetrate, out int bounce)
        {
            if (PENETRATION_SPECS.TryGetValue(itemId, out var entry))
            {
                penetrate = entry.penetrate;
                bounce = entry.bounce;
                return true;
            }
            penetrate = 0;
            bounce = 0;
            return false;
        }

        internal static void RegisterPenetrationSpec(int itemId, int penetrate, int bounce)
        {
            if (itemId < 0) return;
            PENETRATION_SPECS[itemId] = (penetrate, bounce);
        }

        private static readonly GunSpec[] GUN_SPECS =
        {
            // 1. .22 LR：轻量化安静清杂弹，锚定普通丧尸 600 HP 需躯干 5~7 枪 / 爆头 3 枪；回调美洲180 与自制枪虚高面板
            new GunSpec(410, damage: 100f, interval: 0.15f, range: 20f, angle: 5.5f, recoil: 0.14f, reload: 2.6f, hp: 300f, tempPerShot: 2.0f, partModifiable: new[] { false, true, false }, bulletSpeed: 250f, bulletForce: 20f),
            new GunSpec(411, damage: 110f, interval: 0.14f, range: 22f, angle: 4.2f, recoil: 0.14f, reload: 3.2f, hp: 340f, tempPerShot: 2.0f, partModifiable: new[] { false, true, false }, bulletSpeed: 270f, bulletForce: 24f),
            new GunSpec(412, damage: 115f, interval: 0.13f, range: 24f, noise: 14f, angle: 2.4f, recoil: 0.10f, hp: 380f, tempPerShot: 1.6f, bulletSpeed: 285f, bulletForce: 24f),
            new GunSpec(407, damage: 126f, interval: 0.11f, range: 28f, noise: 18f, angle: 1.9f, recoil: 0.09f, hp: 450f, tempPerShot: 1.2f, bulletSpeed: 340f, bulletForce: 30f),
            new GunSpec(408, damage: 122f, interval: 0.067f, range: 26f, noise: 20f, angle: 2.4f, recoil: 0.08f, defaultMagId: 708, magSize: 30, hp: 480f, bulletSpeed: 350f, bulletForce: 28f),
            new GunSpec(417, damage: 92f, interval: 0.05f, range: 24f, noise: 26f, angle: 4.2f, recoil: 0.11f, reload: 2.7f, hp: 520f, sizeX: 7, sizeY: 3, bulletSpeed: 310f, bulletForce: 22f, ammoPlusOne: false),
            new GunSpec(475, damage: 105f, hp: 220f, bulletSpeed: 230f, bulletForce: 22f),

            // 2. 9x19mm：对 600 HP 普通丧尸 4 枪躯干 / 2~3 枪爆头；回调 2011 的 1200rpm，修复 MP9 初速(160->375)与副武器槽位，修复乌兹/MAC11 开膛待击
            new GunSpec(405, damage: 155f, interval: 0.12f, range: 22f, noise: 34f, angle: 3.8f, recoil: 0.20f, hp: 420f, tempPerShot: 1.4f, bulletSpeed: 330f, bulletForce: 45f),
            new GunSpec(414, damage: 142f, interval: 0.058f, range: 20f, noise: 36f, angle: 5.6f, recoil: 0.30f, hp: 380f, tempPerShot: 1.8f, bulletSpeed: 320f, bulletForce: 42f),
            new GunSpec(409, damage: 165f, interval: 0.13f, range: 23f, noise: 32f, angle: 3.0f, recoil: 0.17f, hp: 400f, tempPerShot: 1.8f, bulletSpeed: 340f, bulletForce: 48f),
            new GunSpec(413, damage: 172f, interval: 0.10f, range: 24f, noise: 32f, angle: 2.1f, recoil: 0.18f, reload: 1.2f, hp: 420f, tempPerShot: 1.8f, bulletSpeed: 360f, bulletForce: 52f),
            new GunSpec(406, damage: 182f, interval: 0.16f, range: 25f, noise: 38f, angle: 2.6f, recoil: 0.32f, reload: 3.0f, hp: 460f, tempPerShot: 2.0f, partModifiable: new[] { false, true, false }, bulletSpeed: 365f, bulletForce: 58f),
            new GunSpec(418, damage: 148f, interval: 0.05f, range: 20f, noise: 35f, angle: 5.8f, recoil: 0.25f, hp: 420f, sizeX: 4, sizeY: 2, bulletSpeed: 335f, bulletForce: 45f, ammoPlusOne: false),
            new GunSpec(416, damage: 162f, interval: 0.067f, range: 24f, noise: 32f, angle: 3.2f, recoil: 0.14f, hp: 460f, sizeX: 4, sizeY: 2, slotSize: WeaponSlotSize.SmallWeapon, bulletSpeed: 375f, bulletForce: 50f),
            new GunSpec(401, damage: 168f, interval: 0.10f, range: 25f, noise: 36f, angle: 3.8f, recoil: 0.19f, hp: 520f, sizeX: 5, sizeY: 3, bulletSpeed: 390f, bulletForce: 54f, ammoPlusOne: false),
            new GunSpec(402, damage: 174f, interval: 0.075f, range: 26f, noise: 34f, angle: 2.6f, recoil: 0.13f, hp: 500f, sizeX: 5, sizeY: 3, bulletSpeed: 400f, bulletForce: 55f),
            new GunSpec(474, damage: 148f, hp: 220f, bulletSpeed: 270f, bulletForce: 44f),

            // 3. .45 ACP：亚音速慢速高停止力 (击退 85~125)，回调原版 M1911 (320->195) 与汤普森 (1000rpm->750rpm)，穿甲回调为 AP 0
            new GunSpec(419, damage: 195f, interval: 0.14f, range: 22f, noise: 35f, angle: 3.2f, recoil: 0.30f, reload: 1.6f, hp: 420f, tempPerShot: 2.0f, bulletSpeed: 260f, bulletForce: 90f),
            new GunSpec(422, damage: 182f, interval: 0.085f, range: 20f, noise: 38f, angle: 5.0f, recoil: 0.32f, hp: 400f, bulletSpeed: 255f, bulletForce: 85f),
            new GunSpec(423, damage: 205f, interval: 0.13f, range: 24f, noise: 36f, angle: 3.6f, recoil: 0.21f, hp: 520f, bulletSpeed: 290f, bulletForce: 100f, ammoPlusOne: false),
            new GunSpec(424, damage: 210f, interval: 0.08f, range: 26f, noise: 40f, angle: 3.4f, recoil: 0.22f, hp: 520f, moveSpeed: 0.88f, partModifiable: new[] { true, true, false }, bulletSpeed: 305f, bulletForce: 110f, ammoPlusOne: false, price: 1250f),
            new GunSpec(434, damage: 310f, interval: 0.38f, range: 34f, noise: 8f, angle: 1.5f, recoil: 0.18f, hp: 450f, bulletSpeed: 300f, bulletForce: 125f),

            // 4. 5.56x45mm NATO：对 600 HP 丧尸躯干 3 枪 / 爆头 2 枪（克制不超模），高初速低后坐、AP 1
            new GunSpec(403, damage: 218f, interval: 0.075f, range: 42f, noise: 40f, angle: 2.3f, recoil: 0.15f, hp: 520f, moveSpeed: 0.93f, sizeX: 7, sizeY: 3, bulletSpeed: 680f, bulletForce: 88f, price: 1280f),
            new GunSpec(404, damage: 225f, interval: 0.08f, range: 40f, noise: 40f, angle: 2.4f, recoil: 0.16f, defaultMagId: 703, magSize: 30, hp: 540f, moveSpeed: 0.92f, sizeX: 7, sizeY: 3, bulletSpeed: 690f, bulletForce: 92f, price: 1820f),
            new GunSpec(420, damage: 215f, interval: 0.07f, range: 38f, noise: 40f, angle: 2.7f, recoil: 0.17f, hp: 520f, moveSpeed: 0.96f, sizeX: 6, sizeY: 3, bulletSpeed: 660f, bulletForce: 86f, price: 1850f),
            new GunSpec(421, damage: 222f, interval: 0.075f, range: 45f, noise: 54f, angle: 2.85f, recoil: 0.15f, hp: 960f, moveSpeed: 0.70f, sizeX: 8, sizeY: 3, partModifiable: new[] { true, true, true }, bulletSpeed: 730f, bulletForce: 115f, ammoPlusOne: false, price: 3600f),
            new GunSpec(471, damage: 230f, hp: 200f, bulletSpeed: 520f, bulletForce: 85f),
            new GunSpec(476, damage: 195f, noise: 48f, hp: 180f, sizeX: 4, sizeY: 2, bulletSpeed: 440f, bulletForce: 75f),

            // 5. 7.62x39mm & VSS：AP 2 重火力穿甲与较高后坐噪声；回调 v1.0 过强的 AK/MK47/VSS 伤害，维持合理爆头收益
            new GunSpec(430, damage: 268f, interval: 0.10f, range: 38f, noise: 48f, angle: 3.3f, recoil: 0.29f, hp: 600f, moveSpeed: 0.90f, bulletSpeed: 560f, bulletForce: 140f, price: 1480f),
            new GunSpec(432, damage: 276f, interval: 0.096f, range: 40f, noise: 48f, angle: 2.6f, recoil: 0.24f, hp: 560f, moveSpeed: 0.91f, tempPerShot: 1.5f, actionType: ItemAttr_RangedWeapon.ActionType.FullAuto, bulletSpeed: 580f, bulletForce: 142f, price: 1880f),
            new GunSpec(433, damage: 290f, interval: 0.092f, range: 44f, noise: 56f, angle: 2.55f, recoil: 0.18f, reload: 3.2f, hp: 980f, moveSpeed: 0.76f, sizeX: 8, sizeY: 3, bulletSpeed: 630f, bulletForce: 155f, price: 2650f),
            new GunSpec(415, damage: 252f, interval: 0.092f, range: 34f, noise: 12f, angle: 1.7f, recoil: 0.16f, hp: 500f, sizeX: 7, sizeY: 3, partModifiable: new[] { false, true, true }, bulletSpeed: 305f, bulletForce: 120f, price: 2050f),
            new GunSpec(431, damage: 450f, interval: 0.52f, range: 52f, noise: 50f, angle: 1.3f, recoil: 0.48f, magSize: 5, hp: 420f, tempPerShot: 3.5f, partModifiable: new[] { true, true, false }, bulletSpeed: 680f, bulletForce: 210f),
            new GunSpec(472, damage: 280f, hp: 200f, bulletSpeed: 450f, bulletForce: 130f),
            new GunSpec(477, damage: 235f, noise: 50f, hp: 160f, sizeX: 4, sizeY: 2, bulletSpeed: 380f, bulletForce: 115f),

            // 6. .300 马格南 / .50 BMG / 电磁轨道枪：高初速穿甲与强后坐噪音代价；避免低难度躯干随便一枪秒常规感染者
            new GunSpec(440, damage: 550f, interval: 0.70f, range: 66f, noise: 60f, angle: 0.95f, recoil: 0.65f, hp: 380f, tempPerShot: 4.5f, partModifiable: new[] { true, true, true }, bulletSpeed: 790f, bulletForce: 360f, price: 1520f),
            new GunSpec(441, damage: 610f, interval: 0.65f, range: 70f, noise: 58f, angle: 0.80f, recoil: 0.62f, reload: 2.6f, hp: 420f, tempPerShot: 4.5f, partModifiable: new[] { true, true, false }, bulletSpeed: 820f, bulletForce: 380f, price: 1780f),
            new GunSpec(473, damage: 480f, hp: 160f, bulletSpeed: 540f, bulletForce: 280f),
            new GunSpec(446, damage: 1120f, angle: 2.8f, recoil: 0.90f, hp: 200f, sizeX: 5, sizeY: 2, repairKitCount: 2f, bulletSpeed: 520f, bulletForce: 450f),
            new GunSpec(445, damage: 1720f, interval: 0.68f, range: 100f, noise: 92f, angle: 0.75f, recoil: 0.78f, hp: 380f, moveSpeed: 0.70f, tempPerShot: 5.5f, repairKitCount: 2f, bulletSpeed: 880f, bulletForce: 680f, price: 7800f),
            new GunSpec(465, damage: 580f, range: 60f, angle: 1.0f, hp: 640f, bulletSpeed: 950f, bulletForce: 520f, price: 8800f),

            // 7. 12号霰弹（贴脸爆发、远距离衰减、AP 0 对高甲乏力）
            new GunSpec(400, damage: 520f, range: 24f, angle: 8.8f, reload: 2.2f, hp: 420f, tempPerShot: 3.5f, magSize: 6, sizeX: 7, sizeY: 3, bulletSpeed: 280f, bulletForce: 36f),
            new GunSpec(460, damage: 580f, angle: 9.5f, recoil: 0.65f, hp: 380f, bulletSpeed: 275f, bulletForce: 36f),
            new GunSpec(461, damage: 520f, hp: 260f, bulletSpeed: 265f, bulletForce: 42f),
            new GunSpec(462, damage: 570f, angle: 10.0f, recoil: 0.70f, hp: 360f, bulletSpeed: 265f, bulletForce: 40f),
            new GunSpec(463, damage: 460f, recoil: 0.90f, hp: 280f, sizeX: 4, sizeY: 2, bulletSpeed: 230f, bulletForce: 36f),
            new GunSpec(464, damage: 520f, interval: 0.35f, range: 22f, angle: 9.0f, reload: 4.8f, hp: 480f, bulletSpeed: 260f, bulletForce: 38f),
            new GunSpec(489, damage: 560f, interval: 0.30f, range: 24f, angle: 8.2f, reload: 4.0f, hp: 500f, bulletSpeed: 275f, bulletForce: 40f, price: 2150f),
            new GunSpec(470, damage: 460f, hp: 180f, bulletSpeed: 230f, bulletForce: 42f),

            // 8. 40mm 榴弹发射器（保持原版 800 炸伤克制不膨胀，仅修脆皮耐久与中国湖 +1 Bug）
            new GunSpec(485, magSize: 4, hp: 240f, ammoPlusOne: false, price: 2200f),
            new GunSpec(486, hp: 180f),
            new GunSpec(487, hp: 320f, price: 3800f),
            new GunSpec(488, hp: 560f, price: 4800f),

            // 9. 气枪与弓弩（修补不合理超快射速、过慢弹速与脆皮耐久）
            new GunSpec(491, interval: 0.15f, hp: 280f, bulletSpeed: 210f),
            new GunSpec(493, hp: 320f, bulletSpeed: 250f),
            new GunSpec(494, hp: 380f, bulletSpeed: 265f),
            new GunSpec(497, hp: 240f, bulletSpeed: 235f),
            new GunSpec(495, hp: 380f, bulletSpeed: 240f),
            new GunSpec(496, hp: 340f, bulletSpeed: 260f),
            new GunSpec(498, interval: 0.20f, hp: 240f, bulletSpeed: 215f),

            new GunSpec(450, hp: 340f, partModifiable: new[] { false, true, false }),
            new GunSpec(451, hp: 220f, partModifiable: new[] { false, false, false }),
            new GunSpec(455, hp: 160f),
            new GunSpec(456, hp: 260f),
            new GunSpec(457, hp: 160f),
            new GunSpec(458, hp: 300f),
            new GunSpec(459, hp: 340f),
            new GunSpec(490, hp: 260f),
            new GunSpec(492, hp: 280f)
        };

        private static readonly PartSpec[] PART_SPECS =
        {
            // 短管：提升近战反应射速，代价是初速、动能、精准与隐蔽性下降
            new PartSpec(800, 0.94f, 0.88f, 0.90f, 1.25f, 1.15f, 1.18f, 0.95f, 720f),
            new PartSpec(806, 0.94f, 0.88f, 0.90f, 1.20f, 1.14f, 1.18f, 0.95f, 850f),

            // 长管：+8%~10% 动能与高初速/高精度，代价是枪身偏沉 (+5%~6% 射击间隔)
            new PartSpec(805, 1.08f, 1.05f, 1.18f, 0.80f, 0.92f, 0.96f, 1.10f, 1000f),
            new PartSpec(808, 1.10f, 1.06f, 1.20f, 0.78f, 0.92f, 0.96f, 1.12f, 1100f, RIFLE_BARREL_AMMO_IDS),
            new PartSpec(856, 1.09f, 1.05f, 1.18f, 0.80f, 0.90f, 0.96f, 1.10f, 1000f),

            // 制式消音器：大幅降噪并轻微抑跳，取消免费增伤增速并带 +2%~4% 笨重射速代价
            new PartSpec(802, 0.96f, 1.04f, 0.96f, 0.95f, 0.88f, 0.32f, 1.00f, 550f),
            new PartSpec(803, 0.98f, 1.03f, 0.98f, 0.95f, 0.88f, 0.24f, 1.00f, 750f),
            new PartSpec(807, 0.97f, 1.03f, 0.98f, 0.95f, 0.88f, 0.25f, 1.00f, 750f),
            new PartSpec(812, 1.00f, 1.02f, 1.00f, 0.95f, 0.88f, 0.18f, 1.00f, 800f),
            new PartSpec(840, 0.97f, 1.03f, 0.98f, 0.95f, 0.88f, 0.26f, 1.00f, 750f),
            new PartSpec(850, 0.98f, 1.04f, 0.98f, 0.94f, 0.86f, 0.26f, 1.00f, 600f),
            new PartSpec(855, 1.00f, 1.03f, 1.00f, 0.95f, 0.88f, 0.20f, 1.00f, 750f),

            // 制退器/枪口抑制器：专精控枪压后坐与快补枪，保持大噪声定位区分消音器
            new PartSpec(801, 1.00f, 0.95f, 1.00f, 0.88f, 0.68f, 0.90f, 1.00f, 1000f),
            new PartSpec(804, 1.00f, 0.95f, 1.00f, 0.88f, 0.68f, 0.90f, 1.00f, 1000f),
            new PartSpec(809, 1.00f, 0.95f, 1.00f, 0.88f, 0.68f, 0.90f, 1.00f, 1000f),
            new PartSpec(841, 1.00f, 0.95f, 1.00f, 0.88f, 0.68f, 0.90f, 1.00f, 1000f),

            // 自制消音器：低成本隐蔽方案，牺牲少许初速/精度且属损耗件
            new PartSpec(830, 0.95f, 1.02f, 0.95f, 1.15f, 0.96f, 0.38f, 1.00f, 72f),
            new PartSpec(831, 0.96f, 1.02f, 0.96f, 1.12f, 0.95f, 0.34f, 1.00f, 120f),
            new PartSpec(832, 0.97f, 1.02f, 0.97f, 1.08f, 0.94f, 0.30f, 1.00f, 200f),
            new PartSpec(833, 0.98f, 1.02f, 0.98f, 0.98f, 0.90f, 0.24f, 1.00f, 420f),

            // 枪托：取消凭空加伤害；轻枪托重机动，长枪托重稳枪压后坐
            new PartSpec(820, 1.00f, 0.96f, 1.00f, 0.88f, 0.82f, 1.00f, 1.00f, 1800f, ALL_FIREARM_AMMO_IDS),
            new PartSpec(822, 1.00f, 0.96f, 1.00f, 0.88f, 0.82f, 1.00f, 1.00f, 1800f, ALL_FIREARM_AMMO_IDS),
            new PartSpec(823, 1.00f, 0.96f, 1.00f, 0.88f, 0.82f, 1.00f, 1.00f, 1800f, ALL_FIREARM_AMMO_IDS),
            new PartSpec(826, 1.00f, 0.96f, 1.00f, 0.88f, 0.82f, 1.00f, 1.00f, 1800f),
            new PartSpec(824, 1.00f, 1.02f, 1.00f, 0.75f, 0.65f, 1.00f, 1.06f, 2000f),
            new PartSpec(825, 1.00f, 1.02f, 1.00f, 0.75f, 0.65f, 1.00f, 1.06f, 2000f),
            new PartSpec(821, 1.00f, 0.90f, 1.00f, 1.18f, 1.25f, 1.00f, 1.00f, 1600f),
            new PartSpec(827, 1.00f, 0.98f, 1.00f, 0.84f, 0.76f, 0.75f, 1.00f, 1800f),
            new PartSpec(828, 1.00f, 1.00f, 1.00f, 0.82f, 0.65f, 1.00f, 1.00f, 1400f),

            // 瞄具与激光：红点全息轻便近战强，高倍镜增视野精准但限制近战射速
            new PartSpec(810, 1.00f, 0.98f, 1.00f, 0.85f, 0.94f, 1.00f, 1.18f, 1800f),
            new PartSpec(811, 1.00f, 0.97f, 1.00f, 0.82f, 0.92f, 1.00f, 1.22f, 2000f),
            new PartSpec(813, 1.00f, 1.02f, 1.00f, 0.70f, 0.94f, 1.00f, 1.38f, 1800f),
            new PartSpec(815, 1.00f, 1.02f, 1.00f, 0.70f, 0.94f, 1.00f, 1.38f, 1800f),
            new PartSpec(814, 1.00f, 1.08f, 1.00f, 0.54f, 0.96f, 1.00f, 1.62f, 1800f),
            new PartSpec(816, 1.00f, 1.08f, 1.00f, 0.54f, 0.96f, 1.00f, 1.62f, 1800f),
            new PartSpec(817, 1.00f, 1.15f, 1.00f, 0.40f, 0.96f, 1.00f, 1.90f, 1800f),
            new PartSpec(818, 1.00f, 1.22f, 1.00f, 0.30f, 0.96f, 1.00f, 2.20f, 1800f),
            new PartSpec(870, 1.00f, 0.97f, 1.00f, 0.82f, 0.88f, 1.00f, 1.00f, 1600f),
            new PartSpec(819, 1.00f, 0.96f, 1.00f, 0.78f, 0.84f, 1.00f, 1.06f, 1600f),
            new PartSpec(871, 1.00f, 0.95f, 1.00f, 0.72f, 0.80f, 1.00f, 1.10f, 1600f),
            new PartSpec(875, 1.00f, 1.00f, 1.00f, 0.80f, 0.88f, 1.00f, 1.35f, 1800f),
            new PartSpec(876, 1.00f, 1.10f, 1.00f, 0.52f, 0.90f, 1.00f, 1.90f, 1800f),
            new PartSpec(880, 1.00f, 1.00f, 1.00f, 0.80f, 0.88f, 1.00f, 1.35f, 1800f),
            new PartSpec(881, 1.00f, 1.10f, 1.00f, 0.52f, 0.90f, 1.00f, 1.90f, 1800f)
        };

        private static readonly (int id, int stack)[] AMMO_STACK_SPECS =
        {
            (100, 24), (101, 60), (102, 60), (103, 100), (104, 60),
            (105, 24), (106, 15), (107, 50), (120, 10), (121, 10)
        };

        private static readonly int[] STALE_CRAFT_GUN_IDS =
        {
            400, 401, 402, 403, 404, 405, 406, 407, 408, 409,
            411, 412, 413, 414, 415, 416, 417, 418, 419, 420,
            421, 422, 423, 424, 430, 431, 432, 433, 434, 440,
            441, 445, 460, 462, 463, 464, 485, 487
        };

        // 原版热成像/微光夜视瞄具(4)、弹鼓/弹链/重狙弹匣(9)与隐藏电磁轨道枪(465)：剥离原版廉价工作台/塑料打印配方，独立模式纯搜刮，联动模式走工业产线
        internal static readonly int[] VANILLA_HIGH_TIER_CRAFT_STRIP_IDS =
        {
            875, 876, 880, 881,
            701, 709, 711, 723, 740, 741, 752, 760, 770,
            465
        };
        private static readonly HashSet<IntPtr> _strippedVanillaHighTierPtrs = new HashSet<IntPtr>();

        private static readonly RecipeSpec[] RECIPE_SPECS = BuildRecipeSpecs();

        private static RecipeSpec[] BuildRecipeSpecs()
        {
            var list = new List<RecipeSpec>();
            var metal = RecipeData.CraftAudioClipType.metalClip;
            var tin = RecipeData.CraftAudioClipType.tinCanClip;

            // 1. 战术投掷物：破片手雷 (600)；声光炸弹 (612) 直接解锁原版配方
            list.Add(new RecipeSpec(600, CraftPlatform.workbench, 1, 15f, 3f, 6f, tin, (1108, 1f), (31, 2f), (27, 10f), (35, 1f)));

            // 2. 缺失弹匣：仅保留 3D 塑料打印机 (12) 制造；现代枪械与军用配件全部维持原版纯搜刮定位
            int[] smallMags = { 705, 706, 707, 710, 720, 721 };
            foreach (int id in smallMags)
            {
                list.Add(new RecipeSpec(id, CraftPlatform.Printer_Plastic, 1, 12f, 0f, 4f, metal, (34, 2f), (35, 1f)));
            }
            int[] stdMags = { 704, 708, 750 };
            foreach (int id in stdMags)
            {
                list.Add(new RecipeSpec(id, CraftPlatform.Printer_Plastic, 1, 15f, 0f, 4f, metal, (34, 3f), (35, 1f)));
            }

            return list.ToArray();
        }

        internal static void TryApply(ItemManager im)
        {
            if (im == null || im.itemAttrDic == null || im.itemAttrDic.Count == 0)
            {
                return;
            }

            bool anyChanged = false;

            bool firearmsOn = ZedArsenalPlugin.CfgEnableFirearmOverhaul.Value;
            bool ballisticsOn = ZedArsenalPlugin.CfgEnableBallisticsAndPenetration.Value;

            if (firearmsOn || ballisticsOn)
            {
                anyChanged |= ApplyFirearmOverhaul(im, firearmsOn, ballisticsOn);
            }

            if (ZedArsenalPlugin.CfgEnableAttachmentOverhaul.Value)
            {
                anyChanged |= ApplyAttachmentOverhaul(im);
                if (ZedArsenalPlugin.CfgEnablePhase2PilotArsenal.Value && Phase2PilotContent.IsRegistered)
                {
                    Phase2PilotContent.LinkVanillaGunParts(im);
                }
            }

            if (ZedArsenalPlugin.CfgEnableAmmoAndMagPolish.Value)
            {
                anyChanged |= ApplyAmmoAndMagPolish(im);
            }

            if (ZedArsenalPlugin.CfgEnableGunsmithRecipes.Value)
            {
                anyChanged |= ApplyGunsmithRecipes(im);
            }

            if (anyChanged)
            {
                try { ItemManager.ClearItemDataSpriteCache(); } catch { }

                try
                {
                    var gc = GameController.instance;
                    var cd = gc != null && gc.playerCharacter != null ? gc.playerCharacter.characterData : null;
                    if (cd != null)
                    {
                        SyncCharacterRecipeUnlocks(cd);
                    }
                }
                catch { }
            }
        }

        internal static ItemAttr TryGetAttr(ItemManager im, int itemId)
        {
            if (im == null || im.itemAttrDic == null || itemId < 0)
            {
                return null;
            }
            return im.itemAttrDic.ContainsKey(itemId) ? im.itemAttrDic[itemId] : null;
        }

        internal static void InvalidateDescCache(ItemAttr attr)
        {
            if (attr == null) return;
            attr.runtimeItemDescription = null;
            attr.cachedDescLang = null;
        }

        private static bool ApplyFirearmOverhaul(ItemManager im, bool applyStats, bool applyBallistics)
        {
            float dmgScale = Mathf.Clamp(ZedArsenalPlugin.CfgGlobalGunDamageScale.Value, 0.1f, 10.0f);
            float durScale = Mathf.Clamp(ZedArsenalPlugin.CfgGlobalGunDurabilityScale.Value, 0.1f, 10.0f);

            int updated = 0;
            foreach (var spec in GUN_SPECS)
            {
                var baseAttr = TryGetAttr(im, spec.Id);
                if (baseAttr == null) continue;
                var rw = baseAttr.TryCast<ItemAttr_RangedWeapon>();
                if (rw == null) continue;
                if (_overhauledWeaponPtrs.Contains(rw.Pointer)) continue;

                _overhauledWeaponPtrs.Add(rw.Pointer);

                if (applyStats)
                {
                    if (spec.Damage.HasValue) rw.damage = spec.Damage.Value * dmgScale;
                    else if (Math.Abs(dmgScale - 1.0f) > 0.001f) rw.damage *= dmgScale;

                    if (spec.Hp.HasValue) rw.hp = spec.Hp.Value * durScale;
                    else if (Math.Abs(durScale - 1.0f) > 0.001f) rw.hp *= durScale;

                    if (spec.Interval.HasValue) rw.fireInterval = spec.Interval.Value;
                    if (spec.Range.HasValue) rw.fireRange = spec.Range.Value;
                    if (spec.Noise.HasValue) rw.noiseRange = spec.Noise.Value;
                    if (spec.Angle.HasValue) rw.fireAngle = spec.Angle.Value;
                    if (spec.Recoil.HasValue) rw.recoilIntensity = spec.Recoil.Value;
                    if (spec.Reload.HasValue) rw.reloadTime = spec.Reload.Value;
                    if (spec.MoveSpeed.HasValue) rw.moveSpeedFloat = spec.MoveSpeed.Value;
                    if (spec.TempPerShot.HasValue) rw.temperaturePerShot = spec.TempPerShot.Value;
                    if (spec.DefaultMagId.HasValue) rw.defaultMagazineId = spec.DefaultMagId.Value;
                    if (spec.MagSize.HasValue) rw.magazineSize = spec.MagSize.Value;
                    if (spec.SlotSize.HasValue) rw.weaponSlotSize = spec.SlotSize.Value;
                    if (spec.ActionType.HasValue) rw.gunActionType = spec.ActionType.Value;
                    if (spec.Price.HasValue && rw.itemPrice < spec.Price.Value) rw.itemPrice = spec.Price.Value;

                    if (spec.SizeX.HasValue && spec.SizeY.HasValue)
                    {
                        var curSize = rw.itemSize;
                        int nx = Math.Min(curSize.x, spec.SizeX.Value);
                        int ny = Math.Min(curSize.y, spec.SizeY.Value);
                        rw.itemSize = new Vector2Int(nx, ny);
                    }

                    if (spec.PartModifiable != null)
                    {
                        var arr = rw.partModifiable;
                        if (arr == null || arr.Length < spec.PartModifiable.Length)
                        {
                            arr = new Il2CppStructArray<bool>(spec.PartModifiable.Length);
                            rw.partModifiable = arr;
                        }
                        for (int i = 0; i < spec.PartModifiable.Length; i++)
                        {
                            arr[i] = spec.PartModifiable[i];
                        }
                    }

                    if (spec.Id == 421)
                    {
                        rw.gunstockOffset = new Vector2(0.2500f, 0.0938f);
                        rw.barrelOffset = new Vector2(0.8906f, 0.1562f);
                    }
                    else if (spec.Id == 415)
                    {
                        rw.gunstockOffset = new Vector2(0.2031f, 0.0781f);
                    }
                    else if (spec.Id == 440)
                    {
                        rw.gunstockOffset = new Vector2(0.2031f, 0.0312f);
                    }
                    else if (spec.Id == 420)
                    {
                        // 原版 TAR-21 (420_Part0) 枪管右端位于 x=48px；原版 barrelOffset.x=0.3400 叠加 25px 基准枪口偏内至 46.76px，校准至 0.3650f (48.36px) 兼顾原版与模组枪口严丝合缝
                        rw.barrelOffset = new Vector2(0.3650f, 0.1100f);
                    }

                    if (spec.RepairKitCount.HasValue && rw.repairData != null && rw.repairData.recipeItems != null)
                    {
                        var rList = rw.repairData.recipeItems;
                        for (int i = 0; i < rList.Count; i++)
                        {
                            if (rList[i] != null && rList[i].itemId == 53)
                            {
                                rList[i].itemNumber = spec.RepairKitCount.Value;
                            }
                        }
                    }
                }

                if (applyBallistics)
                {
                    if (spec.BulletSpeed.HasValue) rw.bulletSpeed = spec.BulletSpeed.Value;
                    if (spec.BulletForce.HasValue) rw.bulletForce = spec.BulletForce.Value;
                    if (spec.AmmoPlusOne.HasValue) rw.ammoPlusOne = spec.AmmoPlusOne.Value;
                }

                InvalidateDescCache(rw);
                updated++;
            }

            if (applyStats)
            {
                (int id, float floorPrice)[] gearPriceFloors =
                {
                    (1617, 480f),
                    (1618, 480f),
                    (1625, 1450f),
                    (10030, 620f),
                    (10040, 6800f),
                    (10100, 520f),
                    (10110, 450f),
                    (10240, 1280f),
                    (10910, 2200f),
                    (10940, 1950f),
                    (10950, 2400f)
                };
                for (int g = 0; g < gearPriceFloors.Length; g++)
                {
                    var ga = TryGetAttr(im, gearPriceFloors[g].id);
                    if (ga != null && ga.itemPrice < gearPriceFloors[g].floorPrice)
                    {
                        ga.itemPrice = gearPriceFloors[g].floorPrice;
                        InvalidateDescCache(ga);
                        updated++;
                    }
                }
            }

            if (updated > 0)
            {
                ZedArsenalPlugin.LogSource.LogInfo($"[ZedArsenal] 已重校 {updated} 把原版远程武器（基础属性={applyStats}, 弹道穿甲={applyBallistics}, 伤害倍率={dmgScale:0.00}, 耐久倍率={durScale:0.00}）。");
                return true;
            }
            return false;
        }

        private static bool ApplyAttachmentOverhaul(ItemManager im)
        {
            int updated = 0;
            foreach (var spec in PART_SPECS)
            {
                var baseAttr = TryGetAttr(im, spec.Id);
                if (baseAttr == null) continue;
                var gp = baseAttr.TryCast<ItemAttr_GunPart>();
                if (gp == null) continue;
                if (_overhauledPartPtrs.Contains(gp.Pointer)) continue;

                _overhauledPartPtrs.Add(gp.Pointer);

                gp.damageFloat = spec.DamageFloat;
                gp.fireIntervalFloat = spec.FireIntervalFloat;
                gp.speedFloat = spec.SpeedFloat;
                gp.accuracyFloat = spec.AccuracyFloat;
                gp.recoilIntensityFloat = spec.RecoilFloat;
                gp.noiseFloat = spec.NoiseFloat;
                gp.sightRangeFloat = spec.SightRangeFloat;
                gp.firingDurability = spec.FiringDurability;

                if (spec.AmmoIds != null)
                {
                    var arr = new Il2CppStructArray<int>(spec.AmmoIds.Length);
                    for (int i = 0; i < spec.AmmoIds.Length; i++)
                    {
                        arr[i] = spec.AmmoIds[i];
                    }
                    gp.ammoIds = arr;
                }

                InvalidateDescCache(gp);
                updated++;
            }

            if (updated > 0)
            {
                ZedArsenalPlugin.LogSource.LogInfo($"[ZedArsenal] 已重做 {updated} 种枪械配件的物理逻辑与耐久。");
                return true;
            }
            return false;
        }

        private static bool ApplyAmmoAndMagPolish(ItemManager im)
        {
            int updated = 0;

            foreach (var (id, newStack) in AMMO_STACK_SPECS)
            {
                var attr = TryGetAttr(im, id);
                if (attr == null || _overhauledAmmoMagPtrs.Contains(attr.Pointer)) continue;
                _overhauledAmmoMagPtrs.Add(attr.Pointer);

                if (attr.stackNumber < newStack)
                {
                    attr.stackNumber = newStack;
                }
                InvalidateDescCache(attr);
                updated++;
            }

            int[] stdBoxMagIds = { 700, 702, 703, 704, 705, 706, 707, 708, 710, 720, 721, 722, 750, 751 };
            foreach (int id in stdBoxMagIds)
            {
                var baseAttr = TryGetAttr(im, id);
                if (baseAttr == null) continue;
                var mag = baseAttr.TryCast<ItemAttr_Magazine>();
                if (mag == null || _overhauledAmmoMagPtrs.Contains(mag.Pointer)) continue;
                _overhauledAmmoMagPtrs.Add(mag.Pointer);

                if (id == 722)
                {
                    var cur = mag.itemSize;
                    mag.itemSize = new Vector2Int(Math.Min(cur.x, 1), Math.Min(cur.y, 2));
                }
                if (id == 702 || id == 708)
                {
                    mag.magazineFit = ItemAttr_Magazine.MagazineFit.PrimaryAndSecondary;
                }
                mag.durabilityCostPerShot = 0.05f;

                InvalidateDescCache(mag);
                updated++;
            }

            int[] heavyMagIds = { 760, 770 };
            foreach (int id in heavyMagIds)
            {
                var baseAttr = TryGetAttr(im, id);
                if (baseAttr == null) continue;
                var mag = baseAttr.TryCast<ItemAttr_Magazine>();
                if (mag == null || _overhauledAmmoMagPtrs.Contains(mag.Pointer)) continue;
                _overhauledAmmoMagPtrs.Add(mag.Pointer);

                mag.durabilityCostPerShot = 0.08f;

                InvalidateDescCache(mag);
                updated++;
            }

            int[] drumBeltMagIds = { 701, 709, 711, 723, 740, 741, 752 };
            foreach (int id in drumBeltMagIds)
            {
                var baseAttr = TryGetAttr(im, id);
                if (baseAttr == null || _overhauledAmmoMagPtrs.Contains(baseAttr.Pointer)) continue;
                _overhauledAmmoMagPtrs.Add(baseAttr.Pointer);
                InvalidateDescCache(baseAttr);
                updated++;
            }

            if (updated > 0)
            {
                ZedArsenalPlugin.LogSource.LogInfo($"[ZedArsenal] 已完成 {updated} 项弹药堆叠扩容与弹匣体验优化。");
                return true;
            }
            return false;
        }

        internal static int StripVanillaHighTierRecipesOnce(ItemManager im)
        {
            if (im == null || im.itemAttrDic == null) return 0;
            int stripped = 0;
            for (int i = 0; i < VANILLA_HIGH_TIER_CRAFT_STRIP_IDS.Length; i++)
            {
                var attr = TryGetAttr(im, VANILLA_HIGH_TIER_CRAFT_STRIP_IDS[i]);
                if (attr == null || _strippedVanillaHighTierPtrs.Contains(attr.Pointer)) continue;
                _strippedVanillaHighTierPtrs.Add(attr.Pointer);
                StripAllRecipesFromAttr(im, attr);
                stripped++;
            }
            return stripped;
        }

        private static bool ApplyGunsmithRecipes(ItemManager im)
        {
            int strippedVanilla = StripVanillaHighTierRecipesOnce(im);
            int added = 0;

            // 解锁声光炸弹 (612) 原版手搓配方
            var buzzerAttr = TryGetAttr(im, 612);
            if (buzzerAttr != null && !buzzerAttr.unlockByDefault)
            {
                buzzerAttr.unlockByDefault = true;
                InvalidateDescCache(buzzerAttr);
            }
            RegisterAutoUnlock(612);

            foreach (var spec in RECIPE_SPECS)
            {
                var attr = TryGetAttr(im, spec.ItemId);
                if (attr == null) continue;

                RegisterAutoUnlock(spec.ItemId);

                if (_appliedRecipeKeys.Contains((spec.ItemId, spec.Platform))) continue;

                if (!HasRecipeOnPlatform(attr, spec.Platform))
                {
                    var recipe = BuildRecipeData(spec);
                    AppendRecipeToAttr(attr, recipe);
                    AppendRecipeToGlobalList(im, recipe);
                    added++;
                }

                if (!attr.unlockByDefault)
                {
                    attr.unlockByDefault = true;
                }
                InvalidateDescCache(attr);
                _appliedRecipeKeys.Add((spec.ItemId, spec.Platform));
            }

            if (added > 0 || strippedVanilla > 0)
            {
                ZedArsenalPlugin.LogSource.LogInfo($"[ZedArsenal] 已补全 {added} 条基础盒匣与破片手雷配方，清理 {strippedVanilla} 项越阶热成像/夜视/重型弹鼓工作台配方，并解锁声光炸弹（制式枪械、高阶瞄具与重型弹鼓弹链保持纯搜刮）。");
                return true;
            }
            return false;
        }

        internal static void RegisterAutoUnlock(int itemId)
        {
            if (itemId < 0) return;
            if (_autoUnlockItemSet.Add(itemId))
            {
                _autoUnlockItemIds.Add(itemId);
            }
        }

        internal static RecipeData CreateCustomCraftRecipe(
            int outputItemId,
            CraftPlatform platform,
            int outputCount,
            float craftMinutes,
            float iqReq,
            float craftReq,
            RecipeData.CraftAudioClipType audioType,
            params (int id, float count)[] ingredients)
        {
            return BuildRecipeData(new RecipeSpec(outputItemId, platform, outputCount, craftMinutes, iqReq, craftReq, audioType, ingredients));
        }

        internal static bool HasCraftRecipeOnPlatform(ItemAttr attr, CraftPlatform platform) => HasRecipeOnPlatform(attr, platform);

        internal static void AppendCraftRecipeToAttr(ItemAttr attr, RecipeData recipe) => AppendRecipeToAttr(attr, recipe);

        private static bool HasRecipeOnPlatform(ItemAttr attr, CraftPlatform platform)
        {
            var ary = attr.recipeDataAry;
            if (ary == null) return false;
            for (int i = 0; i < ary.Length; i++)
            {
                var r = ary[i];
                if (r != null && r.itemId == attr.itemId && r.craftPlatform == platform)
                {
                    return true;
                }
            }
            return false;
        }

        private static RecipeData BuildRecipeData(RecipeSpec spec)
        {
            var recipe = new RecipeData();
            recipe.itemId = spec.ItemId;
            recipe.outputItemNumber = spec.OutputCount;
            recipe.toolType = ToolType.None;
            recipe.craftPlatform = spec.Platform;
            recipe.craftAudioClipType = spec.AudioType;
            recipe.craftTime = spec.CraftMinutes / 1440f; // 原版 craftTime 单位为「天」(1 天 = 1440 游戏分钟)
            recipe.fatigueCost = spec.Platform == CraftPlatform.Printer_Plastic ? 0f : 2f;
            recipe.iqReqiared = spec.IqReq;
            recipe.craftReqiared = spec.CraftReq;
            recipe.craftDifficultyLevel = 0;
            recipe.sortPriority = 0;
            recipe.outputBodyPartIndex = -1;

            var ingList = new Il2CppSystem.Collections.Generic.List<RecipeItemData>();
            foreach (var (ingId, count) in spec.Ingredients)
            {
                if (ingId < 0 || count <= 0f) continue; // 木材 itemId == 0，严禁写 <= 0
                var item = new RecipeItemData();
                item.itemId = ingId;
                item.itemNumber = count;
                ingList.Add(item);
            }
            recipe.recipeItems = ingList;
            return recipe;
        }

        private static void AppendRecipeToAttr(ItemAttr attr, RecipeData recipe)
        {
            var oldArr = attr.recipeDataAry;
            int oldLen = oldArr != null ? oldArr.Length : 0;
            var newArr = new Il2CppReferenceArray<RecipeData>(oldLen + 1);
            for (int i = 0; i < oldLen; i++)
            {
                newArr[i] = oldArr[i];
            }
            newArr[oldLen] = recipe;
            attr.recipeDataAry = newArr;
        }

        internal static RecipeData CreateReloadingRecipe(int outputItemId, int outputCount, params (int id, float count)[] ingredients)
        {
            var recipe = BuildRecipeData(new RecipeSpec(
                outputItemId,
                CraftPlatform.reloader,
                outputCount,
                18f,
                0f,
                0f,
                RecipeData.CraftAudioClipType.metalClip,
                ingredients));
            recipe.fatigueCost = 1f;
            return recipe;
        }

        internal static void AppendRecipeToGlobalList(ItemManager im, RecipeData recipe)
        {
            var all = im.allRecipeList;
            if (all == null) return;
            for (int i = 0; i < all.Count; i++)
            {
                var existing = all[i];
                if (existing != null &&
                    existing.itemId == recipe.itemId &&
                    existing.craftPlatform == recipe.craftPlatform &&
                    existing.outputItemNumber == recipe.outputItemNumber)
                {
                    return;
                }
            }
            all.Add(recipe);
        }

        internal static void UnregisterAutoUnlock(int itemId)
        {
            if (itemId < 0) return;
            if (_autoUnlockItemSet.Remove(itemId))
            {
                _autoUnlockItemIds.Remove(itemId);
            }
        }

        internal static void StripAllRecipesFromAttr(ItemManager im, ItemAttr attr)
        {
            if (attr == null) return;
            UnregisterAutoUnlock(attr.itemId);
            var oldArr = attr.recipeDataAry;
            if (oldArr != null && oldArr.Length > 0 && im != null && im.allRecipeList != null)
            {
                for (int i = 0; i < oldArr.Length; i++)
                {
                    var r = oldArr[i];
                    if (r != null)
                    {
                        try { im.allRecipeList.Remove(r); } catch { }
                    }
                }
            }
            if (im != null && attr.itemId >= 0)
            {
                try { im.UnregisterModRecipes(attr.itemId); } catch { }
            }
            attr.recipeDataAry = new Il2CppReferenceArray<RecipeData>(0);
            attr.unlockByDefault = false;
            InvalidateDescCache(attr);
        }

        internal static void RemoveSpecificRecipesFromAttr(ItemAttr attr, IList<RecipeData> toRemove)
        {
            if (attr == null || toRemove == null || toRemove.Count == 0) return;
            var oldArr = attr.recipeDataAry;
            if (oldArr == null || oldArr.Length == 0) return;

            var ptrSet = new HashSet<IntPtr>();
            for (int i = 0; i < toRemove.Count; i++)
            {
                if (toRemove[i] != null) ptrSet.Add(toRemove[i].Pointer);
            }
            var kept = new List<RecipeData>(oldArr.Length);
            bool changed = false;
            for (int i = 0; i < oldArr.Length; i++)
            {
                var r = oldArr[i];
                if (r != null && ptrSet.Contains(r.Pointer))
                {
                    changed = true;
                    continue;
                }
                if (r != null) kept.Add(r);
            }
            if (changed)
            {
                var next = new Il2CppReferenceArray<RecipeData>(kept.Count);
                for (int i = 0; i < kept.Count; i++) next[i] = kept[i];
                attr.recipeDataAry = next;
                InvalidateDescCache(attr);
            }
        }

        internal static void ResetPlayerSyncSentinel()
        {
            _lastSyncedPlayerCdPtr = IntPtr.Zero;
        }

        private static IntPtr _lastSyncedPlayerCdPtr = IntPtr.Zero;

        internal static void EnsurePlayerRecipesSyncedOnce()
        {
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            var playerCd = player != null ? player.characterData : null;
            if (playerCd == null)
            {
                _lastSyncedPlayerCdPtr = IntPtr.Zero;
                return;
            }
            if (playerCd.Pointer == _lastSyncedPlayerCdPtr) return;
            _lastSyncedPlayerCdPtr = playerCd.Pointer;
            SyncCharacterRecipeUnlocks(playerCd);
        }

        internal static void SyncCharacterRecipeUnlocks(CharacterData cd)
        {
            if (cd == null) return;
            var gc = GameController.instance;
            var playerCd = gc != null && gc.playerCharacter != null ? gc.playerCharacter.characterData : null;
            if (playerCd == null || cd.Pointer != playerCd.Pointer) return;

            bool recipesOn = ZedArsenalPlugin.CfgEnableGunsmithRecipes.Value;
            bool phase2On = ZedArsenalPlugin.CfgEnablePhase2PilotArsenal.Value && Phase2PilotContent.IsRegistered;
            bool tacOn = ZedArsenalPlugin.CfgEnableTacticalAttachments.Value && Phase2PilotContent.IsTacticalRegistered;
            if (!recipesOn && !phase2On && !tacOn) return;

            var unlocked = cd.unlockedCraftItems;
            if (unlocked == null) return;

            bool industryLinked = ArsenalIndustryBridge.IsCrossoverUnlocked(ItemManager.instance);

            // O(1) 快速检查哨兵 ID：旧版制式枪、未联动时的高阶准镜/弹鼓/重狙弹匣/精密配件解锁均已正确同步则直接返回
            bool phase1Ok = !recipesOn || (
                !unlocked.Contains(403) &&
                unlocked.Contains(600) && unlocked.Contains(612) && unlocked.Contains(704) && unlocked.Contains(705) &&
                (industryLinked || (
                    !unlocked.Contains(875) && !unlocked.Contains(876) &&
                    !unlocked.Contains(880) && !unlocked.Contains(881) &&
                    !unlocked.Contains(770) && !unlocked.Contains(760) &&
                    !unlocked.Contains(740) && !unlocked.Contains(741) &&
                    !unlocked.Contains(752) && !unlocked.Contains(465))));
            bool phase2Ok = !phase2On || (
                unlocked.Contains(Phase2PilotContent.IdShell762x51) &&
                unlocked.Contains(Phase2PilotContent.IdShell762x54r) &&
                unlocked.Contains(Phase2PilotContent.IdShell545x39) &&
                unlocked.Contains(Phase2PilotContent.IdShell57x28) &&
                (!Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdShell50Ae) || unlocked.Contains(Phase2PilotContent.IdShell50Ae)) &&
                (!Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdShell58x42) || unlocked.Contains(Phase2PilotContent.IdShell58x42)) &&
                unlocked.Contains(Phase2PilotContent.IdAmmo762x51) &&
                unlocked.Contains(Phase2PilotContent.IdAmmo762x54r) &&
                unlocked.Contains(Phase2PilotContent.IdAmmo545x39) &&
                unlocked.Contains(Phase2PilotContent.IdAmmo57x28) &&
                (!Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdAmmo50Ae) || unlocked.Contains(Phase2PilotContent.IdAmmo50Ae)) &&
                (!Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdAmmo58x42) || unlocked.Contains(Phase2PilotContent.IdAmmo58x42)) &&
                unlocked.Contains(Phase2PilotContent.IdMagVector33) &&
                unlocked.Contains(Phase2PilotContent.IdMagScar20) &&
                unlocked.Contains(Phase2PilotContent.IdMagAn94_30) &&
                unlocked.Contains(Phase2PilotContent.IdMagHk416_30) &&
                (industryLinked || (
                    !unlocked.Contains(Phase2PilotContent.IdMagSvd10) &&
                    !unlocked.Contains(Phase2PilotContent.IdMagP90_50) &&
                    !unlocked.Contains(Phase2PilotContent.IdMagAa12_20) &&
                    !unlocked.Contains(Phase2PilotContent.IdMagAwm_5) &&
                    !unlocked.Contains(Phase2PilotContent.IdMagPkm_100) &&
                    !unlocked.Contains(Phase2PilotContent.IdMagM240b_100) &&
                    !unlocked.Contains(Phase2PilotContent.IdMagM82_10))));
            bool tacOk = !tacOn || (
                unlocked.Contains(Phase2PilotContent.IdPartGripVertical) &&
                unlocked.Contains(Phase2PilotContent.IdPartGripAngled) &&
                unlocked.Contains(Phase2PilotContent.IdPartStockCtrFde) &&
                (industryLinked || (
                    !unlocked.Contains(Phase2PilotContent.IdPartRmrMicro) &&
                    !unlocked.Contains(Phase2PilotContent.IdPartThermalNvg) &&
                    !unlocked.Contains(Phase2PilotContent.IdPartHoloG33) &&
                    !unlocked.Contains(Phase2PilotContent.IdPartSuppSocomRc2) &&
                    !unlocked.Contains(Phase2PilotContent.IdPartStockPrs))));
            if (phase1Ok && phase2Ok && tacOk)
            {
                ArsenalIndustryBridge.SyncCharacterUnlocks(cd);
                return;
            }

            int removedCount = 0;
            if (recipesOn && unlocked.Contains(403))
            {
                for (int i = 0; i < STALE_CRAFT_GUN_IDS.Length; i++)
                {
                    if (unlocked.Remove(STALE_CRAFT_GUN_IDS[i]))
                    {
                        removedCount++;
                    }
                }
            }

            if (!industryLinked)
            {
                for (int i = 0; i < VANILLA_HIGH_TIER_CRAFT_STRIP_IDS.Length; i++)
                {
                    int vid = VANILLA_HIGH_TIER_CRAFT_STRIP_IDS[i];
                    if (unlocked.Remove(vid))
                    {
                        removedCount++;
                    }
                    UnregisterAutoUnlock(vid);
                }
                if (phase2On)
                {
                    int[] hiMags = Phase2PilotContent.GetHighTierMagazineIds();
                    for (int i = 0; i < hiMags.Length; i++)
                    {
                        int mid = hiMags[i];
                        if (mid >= 0)
                        {
                            if (unlocked.Remove(mid))
                            {
                                removedCount++;
                            }
                            UnregisterAutoUnlock(mid);
                        }
                    }
                }
            }

            if (tacOn && !industryLinked)
            {
                int[] highTierParts = Phase2PilotContent.GetHighTierTacticalPartIds();
                for (int i = 0; i < highTierParts.Length; i++)
                {
                    int hiId = highTierParts[i];
                    if (hiId >= 0)
                    {
                        if (unlocked.Remove(hiId))
                        {
                            removedCount++;
                        }
                        UnregisterAutoUnlock(hiId);
                    }
                }
            }

            var existingSet = new HashSet<int>();
            for (int i = 0; i < unlocked.Count; i++)
            {
                existingSet.Add(unlocked[i]);
            }

            int addedCount = 0;
            if (recipesOn)
            {
                for (int i = 0; i < _autoUnlockItemIds.Count; i++)
                {
                    int id = _autoUnlockItemIds[i];
                    if (existingSet.Add(id))
                    {
                        unlocked.Add(id);
                        addedCount++;
                    }
                }
            }
            if (phase2On)
            {
                int[] p2Ids = Phase2PilotContent.GetUnlockableRecipeItemIds();
                for (int i = 0; i < p2Ids.Length; i++)
                {
                    int id = p2Ids[i];
                    if (id >= 0 && existingSet.Add(id))
                    {
                        unlocked.Add(id);
                        addedCount++;
                    }
                }
            }
            if (tacOn)
            {
                int[] tacIds = Phase2PilotContent.GetUnlockableTacticalPartIds();
                for (int i = 0; i < tacIds.Length; i++)
                {
                    int id = tacIds[i];
                    if (id >= 0 && existingSet.Add(id))
                    {
                        unlocked.Add(id);
                        addedCount++;
                    }
                }
            }

            ArsenalIndustryBridge.SyncCharacterUnlocks(cd);

            if (removedCount > 0 || addedCount > 0)
            {
                ZedArsenalPlugin.LogSource.LogInfo($"[ZedArsenal] 已为当前角色同步配方解锁（新增 {addedCount} 项，清理旧解锁/越阶精密配件 {removedCount} 项）。");
            }
        }
    }
}
