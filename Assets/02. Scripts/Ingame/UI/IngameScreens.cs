using System;
using UnityEngine;
using UnityEngine.UIElements;
using static IngameUIStyle;
using System.Collections.Generic;

internal sealed class AssemblyScreen
{
    static readonly Vector2[] SlotPositions =
    {
        new(250, 58), new(380, 58), new(488, 234), new(488, 352),
        new(380, 450), new(250, 450), new(144, 352), new(144, 234)
    };
    static readonly string[] SideNames = { "전방 왼쪽", "전방 오른쪽", "오른쪽 앞", "오른쪽 뒤", "후방 오른쪽", "후방 왼쪽", "왼쪽 뒤", "왼쪽 앞" };
    readonly PlayerController player;
    readonly VisualElement overlay, panel, board, healthFill, confirm;
    readonly Label scrap, title, side, condition, health, damage, interval, range, nearby, footer, confirmText, ghost, pairing;
    readonly Button install, dismantle;
    readonly Button[] slots = new Button[8];
    int selected, dragSource = -1, capturedSlot = -1, pointerId, hover = -1;
    Vector2 dragStart;
    bool dragging;
    LootPickup pendingPart;
    int pendingSlot;
    string notice;

    internal AssemblyScreen(VisualElement overlay, PlayerController player, Action close)
    {
        this.overlay = overlay;
        this.player = player;
        panel = overlay.Q("assembly-panel");
        board = overlay.Q("assembly-board");
        healthFill = overlay.Q("assembly-health-fill");
        confirm = overlay.Q("assembly-confirm");
        scrap = overlay.Q<Label>("assembly-scrap");
        title = overlay.Q<Label>("assembly-title");
        side = overlay.Q<Label>("assembly-side");
        condition = overlay.Q<Label>("assembly-condition");
        health = overlay.Q<Label>("assembly-health");
        damage = overlay.Q<Label>("assembly-damage");
        interval = overlay.Q<Label>("assembly-interval");
        range = overlay.Q<Label>("assembly-range");
        nearby = overlay.Q<Label>("assembly-nearby");
        footer = overlay.Q<Label>("assembly-footer");
        confirmText = overlay.Q<Label>("assembly-confirm-text");
        ghost = overlay.Q<Label>("assembly-ghost");
        pairing = overlay.Q<Label>("assembly-pairing");
        install = overlay.Q<Button>("assembly-install");
        dismantle = overlay.Q<Button>("assembly-dismantle");
        overlay.Q<Button>("assembly-close").clicked += close;
        overlay.Q<Button>("assembly-back").clicked += close;
        overlay.Q<Button>("assembly-upgrade").SetEnabled(false);
        overlay.RegisterCallback<GeometryChangedEvent>(_ => Resize());
        board.generateVisualContent += DrawBoard;
        for (int i = 0; i < slots.Length; i++)
        {
            int index = i;
            var slot = overlay.Q<Button>($"slot-{i}");
            slot.RegisterCallback<PointerDownEvent>(e => BeginDrag(e, index), TrickleDown.TrickleDown);
            slot.RegisterCallback<PointerMoveEvent>(MoveDrag, TrickleDown.TrickleDown);
            slot.RegisterCallback<PointerUpEvent>(EndDrag, TrickleDown.TrickleDown);
            slot.RegisterCallback<PointerCaptureOutEvent>(_ => ResetDrag());
            slot.clicked += () => Select(index);
            slots[i] = slot;
        }
        install.clicked += Install;
        dismantle.clicked += () =>
        {
            player.DismantleFromAssembly(selected);
            pendingPart = null;
            notice = "분해 완료 고철을 회수했습니다";
            Refresh();
        };
        overlay.Q<Button>("assembly-accept").clicked += () =>
        {
            notice = pendingPart && player.InstallFromAssembly(pendingSlot, pendingPart) ? "교체 완료" : "교체할 부품을 다시 선택하세요";
            pendingPart = null;
            Refresh();
        };
        overlay.Q<Button>("assembly-cancel").clicked += () => { pendingPart = null; Refresh(); };
        confirm.style.display = DisplayStyle.None;
        ghost.style.display = DisplayStyle.None;
    }
    internal void Reset()
    {
        CancelDrag();
        pendingPart = null;
        notice = null;
        Refresh();
    }

    internal void Close(bool updateVisuals = true)
    {
        pendingPart = null;
        notice = null;
        if (updateVisuals && overlay.panel != null) CancelDrag();
        else
        {
            // A detached panel may already have released its native style/layout data.
            capturedSlot = dragSource = hover = -1;
            dragging = false;
        }
    }

    void Resize() => IngameUIStyle.Fit(overlay, panel, 1108, 620);

    void Select(int slot)
    {
        if (SaveTutorialSession.Active && (IngameTutorial.CurrentStep != TutorialStep.AssemblyMove || player.Layout.MountAt(slot)?.weapon == null)) return;
        selected = slot;
        pendingPart = null;
        notice = null;
        Refresh();
    }

    internal void Refresh()
    {
        if (overlay.panel == null || !player || player.Layout == null) return;
        var layout = player.Layout;
        scrap.text = player.Scrap.ToString();
        int equipped = 0;
        var mount = layout.MountAt(selected);
        int partner = mount?.weapon != null ? WeaponLayout.Partner(mount.weapon.kind, selected) : -1;
        for (int i = 0; i < slots.Length; i++)
        {
            var item = layout.MountAt(i);
            if (item?.weapon != null) equipped++;
            slots[i].SetEnabled(!SaveTutorialSession.Active ||
                (IngameTutorial.CurrentStep == TutorialStep.AssemblyMove && item?.weapon != null));
            bool open = layout.IsOpenSlot(i);
            int unlock = layout.UnlockTime(i);
            var icon = item?.weapon != null ? IngameSpriteCatalog.DropWeapon(item.weapon.kind)?.sprite : null;
            slots[i].text = !open ? $"{unlock / 60}:{unlock % 60:00} 해금" : item?.weapon == null ? "+" :
                icon ? "" : WeaponCatalog.ShortName(item.weapon.kind);
            IngameUIStyle.WeaponIcon(slots[i], $"assembly-weapon-icon-{i}", icon);
            slots[i].EnableInClassList("locked", !open);
            slots[i].EnableInClassList("empty", open && item?.weapon == null);
            slots[i].EnableInClassList("broken", item?.weapon != null && item.Hp <= 0);
            slots[i].style.color = Text;
            bool highlight = i == selected || i == partner;
            slots[i].EnableInClassList("selected", highlight || (i == hover && dragging));
            var slotLabel = overlay.Q<Label>($"assembly-slot-label-{i}");
            slotLabel.style.color = i == selected ? Gold : Muted;
            slots[i].tooltip = open ? $"{SideNames[i]} 클릭: 선택 / 드래그: 이동" : $"{unlock / 60}:{unlock % 60:00}에 열림";
        }
        bool occupied = mount?.weapon != null;
        overlay.Q<Label>("assembly-count").text = $"{equipped} / 8 장착";
        IngameUIStyle.WeaponIcon(overlay, "assembly-detail-icon",
            occupied ? IngameSpriteCatalog.DropWeapon(mount.weapon.kind)?.sprite : null);
        overlay.Q<Label>("assembly-description").text = occupied ? Description(mount.weapon.kind) :
            layout.IsOpenSlot(selected) ? "주변 부품을 선택해 장착하세요" : "전투 시간이 지나면 해금됩니다";
        title.text = occupied ? WeaponCatalog.NameOf(mount.weapon.kind) : layout.IsOpenSlot(selected) ? "빈 슬롯" : "잠긴 슬롯";
        side.text = SideNames[selected] + (partner >= 0 ? " 2칸 사용" : "");
        condition.text = occupied ? mount.Hp > 0 ? "작동 중" : "작동 중지" : "";
        condition.style.color = occupied && mount.Hp <= 0 ? Red : Muted;
        healthFill.style.width = Length.Percent(occupied ? 100f * mount.Hp / mount.MaxHp : 0f);
        health.text = occupied ? $"{mount.Hp} / {mount.MaxHp}" : "—";
        damage.text = occupied ? mount.weapon.damage.ToString("0.#") +
            (mount.weapon.kind == WeaponKind.Shotgun ? $" × {mount.weapon.pellets}" : "") : "—";
        interval.text = occupied ? $"{mount.weapon.interval:0.00}초" : "—";
        range.text = occupied ? $"{mount.weapon.range:0.#}m" : "—";
        var part = player.AssemblyPart;
        bool compatible = part && layout.CanInstall(selected, part.Kind);
        nearby.text = part ? $"주변 부품: {WeaponCatalog.NameOf(part.Kind)} {part.Durability:P0}\n" +
            (compatible ? "선택한 슬롯에 장착할 수 있습니다" : "이 슬롯에는 장착할 수 없습니다") : "장착할 부품이 주변에 없습니다";
        install.text = part ? layout.TargetIsEmpty(part.Kind, selected) ? "장착" : "교체" : "주변 부품 없음";
        install.SetEnabled(compatible && IngameTutorial.Allows(TutorialAction.AssemblyInstall));
        IngameUIStyle.Show(install, part);
        IngameUIStyle.Show(overlay.Q("assembly-upgrade"), !part);
        IngameUIStyle.Show(nearby, part);
        IngameUIStyle.Show(condition, !part);
        overlay.Q<Label>("assembly-dismantle-value").text = occupied ? $"+{WeaponLayout.ScrapValue(mount.weapon.kind)}" : "—";
        dismantle.SetEnabled(occupied && IngameTutorial.Allows(TutorialAction.AssemblyDismantle));
        overlay.Q<Button>("assembly-close").SetEnabled(IngameTutorial.Allows(TutorialAction.AssemblyClose));
        overlay.Q<Button>("assembly-back").SetEnabled(IngameTutorial.Allows(TutorialAction.AssemblyClose));
        if (pendingPart && (pendingPart != part || !pendingPart.IsInReach())) pendingPart = null;
        IngameUIStyle.Show(confirm, pendingPart);
        footer.text = notice ?? "";
        pairing.text = PairingText();
        IngameUIStyle.Show(pairing, pairing.text.Length > 0);
        board.MarkDirtyRepaint();
    }

    void Install()
    {
        if (!IngameTutorial.Allows(TutorialAction.AssemblyInstall)) return;
        var part = player.AssemblyPart;
        if (!part || !player.Layout.CanInstall(selected, part.Kind)) return;
        if (player.Layout.TargetIsEmpty(part.Kind, selected))
            notice = player.InstallFromAssembly(selected, part) ? "장착 완료" : "장착할 수 없습니다";
        else
        {
            pendingPart = part;
            pendingSlot = selected;
            var first = player.Layout.MountAt(selected);
            int other = WeaponLayout.Partner(part.Kind, selected);
            var second = other >= 0 ? player.Layout.MountAt(other) : null;
            string removed = WeaponCatalog.Describe(first, second);
            confirmText.text = $"{WeaponCatalog.NameOf(part.Kind)}로 교체할까요?\n기존 {removed}은 바닥에 떨어집니다.";
        }
        Refresh();
    }

    void BeginDrag(PointerDownEvent e, int slot)
    {
        if (e.button != 0) return;
        Select(slot);
        if (!IngameTutorial.Allows(TutorialAction.AssemblyMove)) return;
        capturedSlot = slot;
        pointerId = e.pointerId;
        dragSource = player.Layout.MountAt(slot)?.weapon != null ? slot : -1;
        dragStart = panel.WorldToLocal(e.position);
        slots[slot].CapturePointer(pointerId);
        e.StopImmediatePropagation();
    }

    void MoveDrag(PointerMoveEvent e)
    {
        if (capturedSlot < 0 || e.pointerId != pointerId || dragSource < 0) return;
        Vector2 point = panel.WorldToLocal(e.position);
        if (!dragging && (point - dragStart).sqrMagnitude < 36f) return;
        dragging = true;
        ghost.text = WeaponCatalog.ShortName(player.Layout.MountAt(dragSource).weapon.kind);
        ghost.style.left = point.x - 55;
        ghost.style.top = point.y - 23;
        ghost.style.display = DisplayStyle.Flex;
        hover = SlotAt(e.position);
        Refresh();
        e.StopImmediatePropagation();
    }

    void EndDrag(PointerUpEvent e)
    {
        if (capturedSlot < 0 || e.pointerId != pointerId) return;
        if (dragging && dragSource >= 0)
        {
            int destination = SlotAt(e.position);
            bool moved = destination >= 0 && player.MoveFromAssembly(dragSource, destination);
            if (moved) selected = destination;
            notice = moved ? "장착 위치 변경 완료" : "호환되는 슬롯으로 옮겨주세요 2칸 무기는 빈 칸 2개가 필요합니다";
        }
        CancelDrag();
        Refresh();
        e.StopImmediatePropagation();
    }

    int SlotAt(Vector2 position)
    {
        for (int i = 0; i < slots.Length; i++) if (slots[i].worldBound.Contains(position)) return i;
        return -1;
    }

    void CancelDrag()
    {
        int captured = capturedSlot;
        capturedSlot = -1;
        if (captured >= 0 && slots[captured].HasPointerCapture(pointerId)) slots[captured].ReleasePointer(pointerId);
        ResetDrag();
    }

    void ResetDrag()
    {
        capturedSlot = dragSource = hover = -1;
        dragging = false;
        ghost.style.display = DisplayStyle.None;
    }

    string PairingText()
    {
        var first = player.Layout.MountAt(0);
        var second = player.Layout.MountAt(1);
        return first?.weapon != null && second?.weapon != null && first != second && first.weapon.kind == second.weapon.kind
            ? "앞쪽 · 집중 사격" : "";
    }

    static string Description(WeaponKind kind) => kind switch
    {
        WeaponKind.MachineGun => "전방의 적에게 빠르게 연속 사격",
        WeaponKind.Shotgun => "가까운 적에게 강력한 한 방",
        WeaponKind.Flamethrower => "가까운 적들을 화염으로 공격",
        WeaponKind.Missile => "먼 거리의 적을 추적하는 미사일",
        WeaponKind.Drill => "접근한 적을 드릴로 공격",
        WeaponKind.Mine => "지뢰를 설치해 접근하는 적을 공격",
        WeaponKind.Emp => "주변 적에게 전자기 펄스 방출",
        WeaponKind.Harpoon => "적을 향해 작살 발사",
        _ => ""
    };

    void DrawBoard(MeshGenerationContext context)
    {
        var p = context.painter2D;
        var mount = player.Layout.MountAt(selected);
        if (mount?.weapon != null)
        {
            Vector2 origin = SlotPositions[selected] + Vector2.one * 41;
            Vector2 forward = (selected / 2) switch { 0 => Vector2.down, 1 => Vector2.right, 2 => Vector2.up, _ => Vector2.left };
            float arc = mount.weapon.kind == WeaponKind.Shotgun ? mount.weapon.spread : mount.weapon.arc;
            float distance = Mathf.Clamp(mount.weapon.range * 12f, 50f, 128f);
            p.fillColor = new Color(Gold.r, Gold.g, Gold.b, .06f);
            p.strokeColor = new Color(Gold.r, Gold.g, Gold.b, .18f);
            p.lineWidth = 1.5f;
            p.BeginPath();
            p.MoveTo(origin);
            for (int i = 0; i <= 20; i++)
            {
                Vector2 direction = Quaternion.Euler(0, 0, Mathf.Lerp(-arc * .5f, arc * .5f, i / 20f)) * forward;
                p.LineTo(origin + direction * distance);
            }
            p.ClosePath();
            p.Fill();
            p.Stroke();
        }
        var a = player.Layout.MountAt(0);
        var b = player.Layout.MountAt(1);
        if (a?.weapon != null && b?.weapon != null && a != b && a.weapon.kind == b.weapon.kind)
        {
            p.strokeColor = new Color(Gold.r, Gold.g, Gold.b, .65f);
            p.lineWidth = 2f;
            p.BeginPath();
            p.MoveTo(new Vector2(250, 58));
            p.LineTo(new Vector2(250, 51));
            p.LineTo(new Vector2(462, 51));
            p.LineTo(new Vector2(462, 58));
            p.Stroke();
        }
    }

    static void DashedRect(Painter2D p, Rect r)
    {
        Vector2[] points = { r.min, new(r.xMax, r.yMin), r.max, new(r.xMin, r.yMax) };
        for (int edge = 0; edge < 4; edge++)
        {
            Vector2 start = points[edge], end = points[(edge + 1) % 4];
            float length = Vector2.Distance(start, end);
            Vector2 direction = (end - start).normalized;
            for (float t = 0; t < length; t += 13f)
            {
                p.BeginPath();
                p.MoveTo(start + direction * t);
                p.LineTo(start + direction * Mathf.Min(t + 7f, length));
                p.Stroke();
            }
        }
    }

}

internal sealed class IngameHud
{
    readonly PlayerController player;
    readonly VisualElement stage, minimap, boostFill;
    readonly Label nextEvent, boostState;
    readonly Label[] slots = new Label[8];
    readonly VisualElement[] durability = new VisualElement[8];
    readonly VisualElement[] durabilityTracks = new VisualElement[8];
    readonly Camera camera;

    internal IngameHud(VisualElement root, PlayerController player)
    {
        this.player = player;
        camera = Camera.main;
        stage = root.Q("v6-hud");
        minimap = stage.Q("minimap");
        // Enlarge the map and its painted markers together; the HUD's viewport scale still applies.
        minimap.style.width = 368f;
        minimap.style.height = 224f;
        minimap.style.paddingLeft = minimap.style.paddingRight = 20f;
        minimap.style.paddingTop = minimap.style.paddingBottom = 20f;
        boostFill = stage.Q("boost-fill");
        nextEvent = stage.Q<Label>("next-event");
        boostState = stage.Q<Label>("boost-state");
        for (int i = 0; i < slots.Length; i++)
        {
            slots[i] = stage.Q<Label>($"hud-slot-{i}");
            durability[i] = stage.Q($"hud-durability-{i}");
            durabilityTracks[i] = stage.Q($"hud-durability-track-{i}");
        }
        stage.Q<Button>("hud-pause").clicked += () =>
        {
            if (IngameTutorial.Allows(TutorialAction.PauseOpen)) player.SetPauseOpen(true);
        };
        // The marker is an authoring preview; the live map is painted from gameplay data.
        var preview = minimap.Q("minimap-preview");
        if (preview != null) preview.style.display = DisplayStyle.None;
        minimap.generateVisualContent += DrawMap;
        root.RegisterCallback<GeometryChangedEvent>(_ => Resize(root));
        Resize(root);
    }

    void Resize(VisualElement root)
    {
        float width = root.layout.width, height = root.layout.height;
        if (root.panel == null || width <= 0 || height <= 0 || !float.IsFinite(width) || !float.IsFinite(height)) return;
        // The UXML fills its panel in edit mode too. At runtime keep edge anchors on
        // the viewport while scaling the 1920 x 1080 design uniformly.
        float scale = Mathf.Min(width / 1920f, height / 1080f);
        stage.style.right = stage.style.bottom = StyleKeyword.Auto;
        stage.style.width = width / scale;
        stage.style.height = height / scale;
        stage.style.scale = new Scale(Vector3.one * scale);
    }

    internal void Refresh()
    {
        float progress = player.BoostReadyFraction;
        boostFill.style.width = Length.Percent(progress * 100);
        boostFill.style.backgroundColor = progress >= 1 ? Gold : Raised;
        boostState.text = progress >= 1 ? "부스터" : "충전 중";
        var encounter = BossEncounterController.Instance;
        int time = GameTimeManager.Instance ? (int)GameTimeManager.Instance.ElapsedSeconds : 0;
        nextEvent.text = encounter && encounter.Boss ? $"남은 시간 {Mathf.Max(0, (int)encounter.Deadline - time)}초" : "자동 사격 생존 중";
        if (!encounter || !encounter.Boss)
        {
            int nextUnlock = int.MaxValue;
            for (int i = 0; i < slots.Length; i++)
                if (!player.Layout.IsOpenSlot(i) && player.Layout.UnlockTime(i) > time)
                    nextUnlock = Mathf.Min(nextUnlock, player.Layout.UnlockTime(i));
            if (nextUnlock != int.MaxValue) nextEvent.text = $"칸 열림 {nextUnlock - time}초 후";
        }
        if (!SaveTutorialSession.Active && (!encounter || !encounter.Boss))
        {
            if (DustStormEffect.IsActive(time)) nextEvent.text = $"분진 폭풍 남음 {180 - time}초";
        }
        for (int i = 0; i < slots.Length; i++)
        {
            var part = player.Layout.MountAt(i);
            bool open = player.Layout.IsOpenSlot(i), occupied = part?.weapon != null;
            int unlock = player.Layout.UnlockTime(i);
            var icon = occupied ? IngameSpriteCatalog.DropWeapon(part.weapon.kind)?.sprite : null;
            slots[i].text = !open ? $"{unlock / 60}:{unlock % 60:00}" : occupied ? icon ? "" : WeaponCatalog.ShortName(part.weapon.kind) : "";
            IngameUIStyle.WeaponIcon(slots[i], $"hud-weapon-icon-{i}", icon);
            slots[i].style.color = occupied && part.Hp <= 0 ? Red : open ? Ink : Muted;
            slots[i].EnableInClassList("locked", !open);
            slots[i].EnableInClassList("empty", open && !occupied);
            slots[i].EnableInClassList("broken", occupied && part.Hp <= 0);
            slots[i].tooltip = occupied ? WeaponCatalog.NameOf(part.weapon.kind) + (part.Hp <= 0 ? " 파손" : "") : open ? "빈 슬롯" : $"{unlock / 60}:{unlock % 60:00} 해금";
            float condition = occupied ? Mathf.Clamp01((float)part.Hp / Mathf.Max(1, part.MaxHp)) : 0f;
            Show(durabilityTracks[i], open && occupied);
            durability[i].style.width = Length.Percent(condition * 100f);
            durability[i].style.backgroundColor = condition <= .25f ? Red : condition <= .5f ? Gold : new Color32(164, 229, 210, 255);
        }
        minimap.MarkDirtyRepaint();
    }

    void DrawMap(MeshGenerationContext context)
    {
        var encounter = BossEncounterController.Instance;
        Rect arena = encounter ? encounter.Arena : new Rect(-40, -40, 80, 80);
        if (arena.width <= 0 || arena.height <= 0) return;
        var p = context.painter2D;
        Rect bounds = minimap.contentRect;
        float mapScale = Mathf.Min(bounds.width, bounds.height) / 126f;
        float padding = 5f * mapScale;
        Vector2 Map(Vector2 v) => new(bounds.xMin + padding + Mathf.Clamp01((v.x - arena.xMin) / arena.width) * (bounds.width - padding * 2),
            bounds.yMin + padding + (1 - Mathf.Clamp01((v.y - arena.yMin) / arena.height)) * (bounds.height - padding * 2));
        void Dot(Vector2 v, Color color, float radius)
        {
            p.fillColor = color; p.strokeColor = Ink; p.lineWidth = mapScale;
            p.BeginPath(); p.Arc(Map(v), radius * mapScale, 0, 360); p.Fill(); p.Stroke();
        }
        if (camera && camera.orthographic)
        {
            Vector2 center = camera.transform.position;
            var ext = new Vector2(camera.orthographicSize * camera.aspect, camera.orthographicSize);
            Vector2 min = Map(center - ext), max = Map(center + ext);
            p.strokeColor = Text; p.lineWidth = mapScale;
            p.BeginPath(); p.MoveTo(min); p.LineTo(new Vector2(max.x, min.y));
            p.LineTo(max); p.LineTo(new Vector2(min.x, max.y)); p.ClosePath(); p.Stroke();
        }
        foreach (var zone in RepairZone.ActiveZones)
            if (zone && zone.AvailableInSession) Dot(zone.transform.position, Teal, 3);
        var enemies = EnemyManager.Instance;
        if (enemies) foreach (var enemy in enemies.ActiveEnemies)
            if (enemy && enemy.weapon != null) Dot(enemy.transform.position, Gold, 2);
        if (encounter && encounter.Boss && encounter.Boss.State != CrusherBossController.BossState.Dead)
            Dot(encounter.Boss.transform.position, Red, 5);
        if (encounter && encounter.ExitOpen) Dot(encounter.ExitPosition, Color.green, 4);
        Vector2 pos = Map(player.transform.position);
        Vector2 forward = (Vector2)player.transform.up; forward.y = -forward.y;
        Vector2 right = new(-forward.y, forward.x);
        p.fillColor = Text; p.strokeColor = Ink; p.lineWidth = mapScale;
        p.BeginPath(); p.MoveTo(pos + forward * (5 * mapScale));
        p.LineTo(pos + (-forward + right) * (3 * mapScale)); p.LineTo(pos + (-forward - right) * (3 * mapScale));
        p.ClosePath(); p.Fill(); p.Stroke();
    }
}

internal sealed class PauseScreen
{
    readonly VisualElement overlay, card, menu, settings;
    readonly PlayerController player;
    bool visible, settingsOpen;

    internal PauseScreen(VisualElement parent, PlayerController player)
    {
        this.player = player;
        overlay = parent.Q("pause-menu");
        card = overlay.Q("pause-card");
        menu = overlay.Q("pause-actions");
        settings = overlay.Q("settings-panel");
        overlay.Q<Button>("pause-close").clicked += Resume;
        overlay.Q<Button>("pause-resume").clicked += Resume;
        overlay.Q<Button>("pause-restart").clicked += () => Navigate(player.gameObject.scene.path);
        overlay.Q<Button>("pause-settings").clicked += () => ShowSettings(true);
        overlay.Q<Button>("pause-quit").clicked += () => Navigate("Assets/00. Scenes/Title.unity");
        overlay.Q<Button>("settings-close").clicked += CloseSettingsButton;
        overlay.Q<Button>("settings-back").clicked += CloseSettingsButton;
        var volume = overlay.Q<Slider>("settings-volume");
        var volumeValue = overlay.Q<Label>("settings-volume-value");
        AudioListener.volume = Mathf.Clamp01(IngamePreferences.Volume);
        volume.SetValueWithoutNotify(AudioListener.volume);
        volumeValue.text = $"{Mathf.RoundToInt(AudioListener.volume * 100)}%";
        volume.RegisterValueChangedCallback(e => { IngamePreferences.SetVolume(e.newValue); volumeValue.text = $"{Mathf.RoundToInt(e.newValue * 100)}%"; });
        var shake = overlay.Q<Slider>("settings-shake");
        var shakeValue = overlay.Q<Label>("settings-shake-value");
        shake.SetValueWithoutNotify(IngamePreferences.Shake);
        shakeValue.text = $"{Mathf.RoundToInt(IngamePreferences.Shake * 100)}%";
        shake.RegisterValueChangedCallback(e => { IngamePreferences.SetShake(e.newValue); shakeValue.text = $"{Mathf.RoundToInt(e.newValue * 100)}%"; });
        BindSliderFill(volume);
        BindSliderFill(shake);
        BindSwitch("settings-hit-stop", IngamePreferences.HitStop, IngamePreferences.SetHitStop);
        BindSwitch("settings-low-flash", IngamePreferences.LowFlash, IngamePreferences.SetLowFlash);
        BindSwitch("settings-damage-numbers", IngamePreferences.DamageNumbers, IngamePreferences.SetDamageNumbers);
        ShowSettings(false);
        overlay.RegisterCallback<GeometryChangedEvent>(_ => Resize());
        overlay.style.display = DisplayStyle.None;
    }

    void BindSwitch(string name, bool value, Action<bool> apply)
    {
        var toggle = overlay.Q<Toggle>(name);
        var state = overlay.Q<Label>(name + "-state");
        toggle.SetValueWithoutNotify(value);
        state.text = value ? "켜짐" : "꺼짐";
        toggle.RegisterValueChangedCallback(e =>
        {
            apply(e.newValue);
            state.text = e.newValue ? "켜짐" : "꺼짐";
        });
    }

    static void BindSliderFill(Slider slider)
    {
        var track = slider.Q(className: "unity-base-slider__tracker");
        if (track == null) return;
        var fill = new VisualElement { pickingMode = PickingMode.Ignore };
        fill.AddToClassList("settings-slider-fill");
        track.Add(fill);
        fill.style.width = Length.Percent(slider.value * 100f);
        slider.RegisterValueChangedCallback(e => fill.style.width = Length.Percent(e.newValue * 100f));
    }

    void Resize() => Fit(overlay, card, 604, settingsOpen ? 464 : 374);

    void Navigate(string path)
    {
        if (SaveTutorialSession.Active) return;
        if (!Application.CanStreamedLevelBeLoaded(path)) { Debug.LogWarning("Scene is not in the build list: " + path); return; }
        player.SetPauseOpen(false);
        LoadScene(path);
    }

    void Resume()
    {
        if (IngameTutorial.Allows(TutorialAction.PauseClose)) player.SetPauseOpen(false);
    }

    void CloseSettingsButton() => CloseSettings();
    void ShowSettings(bool show)
    {
        if (show && !IngameTutorial.Allows(TutorialAction.SettingsOpen)) return;
        if (settingsOpen != show) player.PlayWorkshopSound(show ? "UI/Open" : "UI/Close");
        settingsOpen = show;
        card.style.height = show ? 440 : 350;
        menu.style.display = show ? DisplayStyle.None : DisplayStyle.Flex;
        IngameUIStyle.Show(settings, show);
        Resize();
    }

    internal bool CloseSettings()
    {
        if (!settingsOpen) return false;
        if (IngameTutorial.Allows(TutorialAction.SettingsClose)) ShowSettings(false);
        return true;
    }

    internal void SetVisible(bool show)
    {
        bool practice = SaveTutorialSession.Active;
        overlay.Q<Button>("pause-restart").SetEnabled(!practice);
        overlay.Q<Button>("pause-quit").SetEnabled(!practice);
        overlay.Q<Button>("pause-resume").SetEnabled(IngameTutorial.Allows(TutorialAction.PauseClose));
        overlay.Q<Button>("pause-close").SetEnabled(IngameTutorial.Allows(TutorialAction.PauseClose));
        overlay.Q<Button>("pause-settings").SetEnabled(IngameTutorial.Allows(TutorialAction.SettingsOpen));
        overlay.Q<Button>("settings-back").SetEnabled(IngameTutorial.Allows(TutorialAction.SettingsClose));
        overlay.Q<Button>("settings-close").SetEnabled(IngameTutorial.Allows(TutorialAction.SettingsClose));
        if (visible == show) return;
        player.PlayWorkshopSound(show ? "UI/Open" : "UI/Close");
        visible = show;
        if (overlay.panel == null) return;
        ShowSettings(false);
        IngameUIStyle.Show(overlay, show);
        if (show) { overlay.BringToFront(); Resize(); }
    }
}

// Freeze the run's records and loadout before any completion event can change them.
internal sealed class RunSummary
{
    internal readonly BossEncounterController.EncounterResult Result;
    internal readonly float ElapsedSeconds;
    internal readonly int Kills, WeaponCount, Scrap;
    internal readonly string Description;
    internal readonly WeaponSlot[] Slots;

    internal readonly struct WeaponSlot
    {
        internal readonly bool Occupied, Broken;
        internal readonly WeaponKind Kind;
        internal WeaponSlot(WeaponMount mount)
        {
            Occupied = mount?.weapon != null && mount.equipped;
            Broken = Occupied && mount.Hp <= 0;
            Kind = Occupied ? mount.weapon.kind : default;
        }
    }

    internal RunSummary(BossEncounterController.EncounterResult result, float elapsed, PlayerController player)
    {
        Result = result;
        ElapsedSeconds = Mathf.Max(0f, elapsed);
        Kills = player.KillCount;
        Scrap = player.Scrap;
        Description = result == BossEncounterController.EncounterResult.Victory
            ? "분쇄차를 부수고 녹슨 무덤을 빠져나갔다"
            : player.IsAlive ? "제한 시간 안에 녹슨 무덤을 빠져나가지 못했다" : "차량이 파괴되어 녹슨 무덤에 남겨졌다";
        Slots = new WeaponSlot[player.Layout.SlotCount];
        var unique = new HashSet<WeaponMount>();
        for (int i = 0; i < Slots.Length; i++)
        {
            var mount = player.Layout.MountAt(i);
            Slots[i] = new WeaponSlot(mount);
            // A two-slot missile launcher is one weapon; broken parts still count as attached.
            if (Slots[i].Occupied) unique.Add(mount);
        }
        WeaponCount = unique.Count;
    }
}

internal sealed class ResultScreen
{
    readonly VisualElement overlay, card;
    readonly Label title, description, elapsed, kills, weaponCount, salvage;
    RunSummary shown;

    internal ResultScreen(VisualElement parent)
    {
        overlay = parent.Q("run-result");
        card = overlay.Q("result-card");
        title = overlay.Q<Label>("result-heading");
        description = overlay.Q<Label>("result-description");
        elapsed = overlay.Q<Label>("result-elapsed");
        kills = overlay.Q<Label>("result-kills");
        weaponCount = overlay.Q<Label>("result-weapons");
        salvage = overlay.Q<Label>("result-salvage");
        overlay.RegisterCallback<GeometryChangedEvent>(_ => Resize());
        var retry = overlay.Q<Button>("result-retry");
        retry.clicked += () =>
        {
            var encounter = BossEncounterController.Instance;
            if (!encounter) return;
            // 승리 확인 후 크레딧 이동
            bool started = encounter.Result == BossEncounterController.EncounterResult.Victory
                ? encounter.MoveToCredits() : encounter.RestartRun();
            if (started) retry.SetEnabled(false);
        };
        // The single-button result layout omits the separate main-menu action.
        var mainMenu = overlay.Q<Button>("result-title");
        if (mainMenu != null)
            mainMenu.clicked += () => IngameUIStyle.LoadScene("Assets/00. Scenes/Title.unity");
        overlay.style.display = DisplayStyle.None;
    }
    internal void Show(RunSummary summary)
    {
        if (summary == null || shown == summary) return;
        shown = summary;
        bool victory = summary.Result == BossEncounterController.EncounterResult.Victory;
        overlay.EnableInClassList("defeat", !victory);
        title.text = victory ? "승리!" : "패배";
        title.style.color = victory ? Text : IngameUIStyle.Red;
        description.text = victory ? "녹슨 무덤 탈출 성공!" :
            summary.Description.Contains("제한 시간") ? "탈출 시간 초과" : "전차 파괴";
        description.tooltip = summary.Description;
        int seconds = Mathf.FloorToInt(summary.ElapsedSeconds);
        elapsed.text = $"{seconds / 60}:{seconds % 60:00}";
        kills.text = summary.Kills.ToString();
        weaponCount.text = summary.WeaponCount.ToString();
        salvage.text = summary.Scrap.ToString();
        overlay.style.display = DisplayStyle.Flex;
        overlay.BringToFront();
        Resize();
        overlay.Focus();
    }

    void Resize() => IngameUIStyle.Fit(overlay, card, 960, 540);

}
