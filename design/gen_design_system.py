"""design/tokens.json을 읽어 WinForms 디자인 시스템 시트(HTML, 선택적으로 PNG)를 만든다.

앱 빌드와 같은 원천(tokens.json)을 쓰므로 tokens.json을 고치고
    .\\build.ps1            → 앱(src/Tokens.g.cs 재생성 후 EXE)
    .\\design\\build-sheet.ps1 → 이 시트
를 돌리면 둘이 함께 바뀐다. 빌드 자체는 Python에 의존하지 않는다.

사용: python design/gen_design_system.py [--tokens design/tokens.json] [--out design/out] [--png]
출력: <out>/YYMMDD_CopyPara_디자인시스템.html (+ .png)
"""
import argparse
import datetime
import html
import json
import shutil
from pathlib import Path

HERE = Path(__file__).resolve().parent
ap = argparse.ArgumentParser()
ap.add_argument("--tokens", default=str(HERE / "tokens.json"))
ap.add_argument("--out", default=str(HERE / "out"))
ap.add_argument("--name", default="CopyPara_디자인시스템")
ap.add_argument("--png", action="store_true", help="Playwright(Chromium)로 PNG도 만든다")
args = ap.parse_args()

J = json.loads(Path(args.tokens).read_text(encoding="utf-8-sig"))

# ── tokens.json 평탄화 (gen-tokens.ps1과 같은 규칙) ──
tokens, themed, named_colors, paddings = {}, {}, {}, {}
for gname, group in J["groups"].items():
    if gname.startswith("$"):
        continue
    for k, v in group["values"].items():
        if group["type"] == "color":
            named_colors[k] = v
        elif group["type"] == "padding":
            paddings[k] = v
        elif isinstance(v, dict):
            themed[k] = (v["dark"], v["light"])
        else:
            tokens[k] = v


def T(k):
    v = tokens[k]
    return int(v) if float(v) == int(v) else v


def TH(k, dark):
    return themed[k][0 if dark else 1]


def hx(s): s = s.lstrip("#"); return tuple(int(s[i:i + 2], 16) for i in (0, 2, 4))
def fmt(c): return "#%02x%02x%02x" % c
def mix(a, b, p): return tuple((a[i] * (100 - p) + b[i] * p) // 100 for i in range(3))
def lin(v): s = v / 255; return s / 12.92 if s <= .04045 else ((s + .055) / 1.055) ** 2.4
def lum(c): return .2126 * lin(c[0]) + .7152 * lin(c[1]) + .0722 * lin(c[2])


pane_colors = [hx(named_colors[f"Pane{i}"]) for i in range(1, 5)]
project = hx(named_colors["ProjectDefault"])
neutral = hx(named_colors["PaneMarkNeutral"])
def pane_mark(c): return tuple((c[j] + neutral[j]) // 2 for j in range(3))


def theme(dark):
    P = {k: hx(v) for k, v in J["colors"]["dark" if dark else "light"].items()}
    c, bg = project, lum(P["Address"])
    for _ in range(T("ContrastSteps")):
        y = lum(c)
        if (max(y, bg) + .05) / (min(y, bg) + .05) >= tokens["ContrastTarget"]:
            break
        c = mix(c, (255, 255, 255) if dark else (0, 0, 0), T("ContrastStep"))
    P["ProjectAccent"] = c
    P["Selected"] = mix(P["Surface"], P["Accent"], TH("MixSelected", dark))
    P["ProjectTint"] = mix(P["Surface"], c, TH("MixProjectTint", dark))
    P["RowHover"] = mix(P["Surface"], P["Text"], TH("MixRowHover", dark))
    P["InactiveText"] = mix(P["Text"], P["Surface"], T("MixInactiveText"))
    P["SelectionActive"] = mix(P["Surface"], c, TH("MixSelectionActive", dark))
    P["RaisedBackground"] = mix(P["Surface"], P["Background"], T("MixRaisedBackground"))
    P["ChipFill"] = mix(P["Surface"], c, T("MixChip"))
    P["QuietIcon"] = mix(P["Text"], P["Muted"], T("MixQuietIcon"))
    return P


def pt(p): return round(p * 96 / 72, 2)
def px(k): return f"{T(k)}px"
def pad(k): l, t, r, b = paddings[k]; return f"{t}px {r}px {b}px {l}px"


icons = [("arrow_back", "E72B"), ("arrow_forward", "E72A"), ("arrow_upward", "E74A"), ("refresh", "E72C"), ("folder", "E8B7"),
         ("description", "E8A5"), ("desktop_windows", "E7F4"), ("storage", "EDA2"), ("lan", "E8CE"), ("download", "E896"),
         ("add", "E710"), ("close", "E711"), ("push_pin", "E718"), ("edit", "E70F"), ("view_list", "E8FD"), ("grid_view", "F0E2"),
         ("chat", "E8BD"), ("expand_more", "E70D"), ("chevron_right", "E76C"), ("caption_minimize", "E921"),
         ("caption_maximize", "E922"), ("caption_close", "E8BB")]


def swatch(name, c, note=""):
    return f'<div class="sw"><i style="background:{fmt(c)}"></i><b>{name}</b><span>{fmt(c)}</span>{f"<em>{note}</em>" if note else ""}</div>'


def column(dark):
    P = theme(dark)
    css = ";".join(f"--{k}:{fmt(v)}" for k, v in P.items())
    sh_a = TH("ShadowAlpha", dark)
    sh = f"rgba(0,0,0,{sh_a / 255:.3f})"
    si = P["ScrollInk"]
    sa = (TH("ScrollAlphaRest", dark), TH("ScrollAlphaHot", dark))
    core = "".join(swatch(k, P[k]) for k in ["Background", "Surface", "Address", "Line", "Hover", "Text", "Muted", "Accent"])
    derived = "".join([
        swatch("Selected", P["Selected"], f"+Accent {TH('MixSelected', dark)}%"),
        swatch("ProjectAccent", P["ProjectAccent"], f"대비 {tokens['ContrastTarget']} 보정"),
        swatch("ProjectTint", P["ProjectTint"], f"+Accent {TH('MixProjectTint', dark)}%"),
        swatch("ChipFill", P["ChipFill"], f"+Accent {T('MixChip')}%"),
        swatch("RowHover", P["RowHover"], f"+Text {TH('MixRowHover', dark)}%"),
        swatch("SelectionActive", P["SelectionActive"], f"+Accent {TH('MixSelectionActive', dark)}%"),
        swatch("SelectionInactive", P["SelectionInactive"]),
        swatch("SelectionIdleEdge", P["SelectionIdleEdge"]),
        swatch("RaisedBackground", P["RaisedBackground"], "Quick Drop"),
        swatch("InactiveText", P["InactiveText"]),
    ])
    panes = "".join(f'<div class="pc"><i style="background:{fmt(c)}"></i><i style="background:{fmt(pane_mark(c))}"></i><span>패널 {n + 1}</span></div>' for n, c in enumerate(pane_colors))
    ic = "".join(f'<div class="icn"><span class="ic">&#x{cp};</span><small>{n}</small></div>' for n, cp in icons)
    sp = "".join(f'<div class="spi"><div class="bar" style="width:{T(k)}px"></div><small>{k[5:]}</small></div>' for k in ["Space2", "Space4", "Space6", "Space8", "Space10", "Space12", "Space16", "Space20"])
    rad = "".join(f'<div class="rd"><div style="border-radius:{T(k)}px">{T(k)}</div><small>{k[6:]}</small></div>' for k in ["RadiusPane", "RadiusMenu", "RadiusControl", "RadiusItem", "RadiusBadge", "RadiusThumb"])
    strokes = "".join(f'<div class="rd"><div style="border:{T(k)}px solid var(--ProjectAccent);border-radius:{T("RadiusControl")}px;background:var(--Surface)"></div><small>{k} {T(k)}</small></div>' for k in ["Hairline", "ActiveRing", "QuickDropRing"])
    types = [("FontTitle", "Display Bold", "기획 프로젝트", "font-family:var(--disp);font-weight:700"),
             ("FontBrand", "Text", "CopyPara", ""), ("FontEmpty", "Text Muted", "열린 탭이 없습니다", "color:var(--Muted)"),
             ("FontBody", "Text", "프로젝트 계획서 검토 의견.hwp", ""), ("FontBody", "Text Bold", "기획 · 활성 패널 제목", "font-weight:700"),
             ("FontSection", "Text Bold Muted", "바로가기", "font-weight:700;color:var(--Muted)"),
             ("FontCaption", "Text Muted", "18개 항목 · 1개 선택", "color:var(--Muted)"),
             ("FontChip", "Text Bold Accent", "01 · 패널 1", "font-weight:700;color:var(--ProjectAccent)")]
    tp = "".join(f'<div class="tr"><em>Tokens.{k}<br><b>{T(k)}pt = {pt(T(k))}px</b> · {w}</em><span style="font-size:{pt(T(k))}px;{s}">{html.escape(t)}</span></div>' for k, w, t, s in types)
    dims = [("CaptionHeight", "ToolCaptionHeight"), ("SidebarWidth", "SidebarCollapsedWidth"), ("PlaceWidth", "PlaceHeight"),
            ("NavHeight", "AddressHeight"), ("PaneHeaderHeight", "PaneTitleHeight"), ("StatusHeight", "ControlHeight"),
            ("ToolButton", "IconSize"), ("PaneGap", "ShadowOffset"), ("WaitingButtonWidth", "CrumbHeight")]
    dim_rows = "".join(f"<tr><td>{a}</td><td>{T(a)}</td><td>{b}</td><td>{T(b)}</td></tr>" for a, b in dims)
    pad_rows = "".join(f"<tr><td>{k}</td><td colspan=3 class=mono>{' · '.join(map(str, v))}</td></tr>" for k, v in paddings.items())
    return f'''
<div class="theme" style="{css}">
 <h2>{"다크" if dark else "라이트"} <small>Palette.IsDark = {"true" if dark else "false"} · 고대비 모드에서는 SystemColors로 대체</small></h2>
 <section><h3>기본 색 · tokens.json colors.{"dark" if dark else "light"}</h3><div class="row">{core}</div></section>
 <section><h3>파생 색 · Mix로 계산 (groups.mix)</h3><div class="row" style="gap:6px;flex-wrap:nowrap">{derived}</div></section>
 <section><h3>패널 색 · groups.pane / alpha</h3><div class="row">{panes}<div class="pc"><i style="background:{sh};outline:1px solid var(--Line)"></i><span>Shadow α{sh_a}</span></div><div class="pc"><i style="background:rgba({si[0]},{si[1]},{si[2]},{sa[0] / 255:.2f})"></i><i style="background:rgba({si[0]},{si[1]},{si[2]},{sa[1] / 255:.2f})"></i><span>스크롤 α{sa[0]}/{sa[1]}</span></div></div></section>
 <section><h3>글자 · groups.font (Segoe UI Variable Text/Display → Segoe UI → 맑은 고딕)</h3>{tp}</section>
 <section class="two"><div><h3>간격 · groups.space</h3><div class="row" style="align-items:flex-end;gap:12px">{sp}</div></div>
  <div><h3>반경 · groups.radius</h3><div class="row" style="gap:8px">{rad}</div></div></section>
 <section class="two"><div><h3>선 굵기 · groups.stroke</h3><div class="row" style="gap:10px">{strokes}</div>
   <h3 style="margin-top:14px">안쪽 여백 · groups.padding (왼·위·오·아래)</h3><table class="dims">{pad_rows}</table></div>
  <div><h3>고정 크기 · groups.size</h3><table class="dims">{dim_rows}</table></div></section>
 <section><h3>아이콘 · UiIcons (Segoe Fluent Icons, {T("IconSize")}px 상자 × 0.84)</h3><div class="row" style="gap:6px">{ic}</div></section>
 <section><h3>컴포넌트 · 실제 토큰 크기</h3>
  <div class="caption"><span class="logo">&#xE8B7;</span><span class="ct">CopyPara</span><span class="cb">&#xE921;</span><span class="cb">&#xE922;</span><span class="cb close">&#xE8BB;</span></div>
  <div class="cap">제목줄 · CaptionHeight {T("CaptionHeight")}</div>
  <div class="nav"><div class="tb"><span class="ic">&#xE72B;</span></div><div class="tb"><span class="ic">&#xE72A;</span></div><div class="tb"><span class="ic">&#xE74A;</span></div>
   <div class="addr"><span class="chip">패널 1</span><span class="seg">C:</span><span class="chev">&#xE76C;</span><span class="seg">내 프로젝트</span><span class="chev">&#xE76C;</span><span class="seg cur">기획</span></div>
   <div class="tb act"><span class="ic">&#xE8FD;</span></div><div class="tb"><span class="ic">&#xF0E2;</span></div></div>
  <div class="cap" style="text-align:left">주소창 · AddressHeight {T("AddressHeight")} · Radius {T("RadiusControl")} · Line 경계 · "패널 N" 칩(ChipFill, RadiusBadge {T("RadiusBadge")}) · 현재 구간 ProjectAccent</div>
  <div class="row" style="align-items:flex-start;gap:22px;margin-top:14px">
   <div class="side">
    <div class="sect">바로가기 <span class="ic sm">&#xE70D;</span></div>
    <div class="place"><span class="ic">&#xE7F4;</span>바탕 화면</div>
    <div class="place hov"><span class="ic">&#xE8A5;</span>문서<small>Hover</small></div>
    <div class="place act"><span class="ic">&#xE8B7;</span>내 프로젝트<small>Selected</small></div>
    <div class="sect">이 PC · 드라이브 <span class="ic sm">&#xE70D;</span></div>
    <div class="place"><span class="ic">&#xEDA2;</span>C:  로컬 디스크</div>
    <div class="cap">사이드바 {T("SidebarWidth")} · 오른쪽 Hairline · 섹션 FontSection Bold · 항목 {T("PlaceWidth")}×{T("PlaceHeight")}</div>
   </div>
   <div>
    <div class="row" style="gap:4px"><div class="tb"><span class="ic">&#xE72B;</span></div><div class="tb hov"><span class="ic">&#xE72C;</span></div><div class="tb act"><span class="ic">&#xE8FD;</span></div><div class="tb foc"><span class="ic">&#xF0E2;</span></div><div class="tb dis"><span class="ic">&#xE72A;</span></div></div>
    <div class="cap" style="text-align:left">ChromeButton {T("ToolButton")} · 기본 · Hover · Selected+Accent · 포커스 · 비활성</div>
    <div class="menu"><div class="mi on">✓<span>다크</span></div><div class="mi"><span>라이트</span></div><hr><div class="mi"><span>Windows 강조색 사용</span></div></div>
    <div class="cap" style="text-align:left">DarkMenuRenderer · DWM ROUNDSMALL · 항목 RadiusItem {T("RadiusItem")}</div>
   </div>
   <div>
    <div class="wait"><div class="wb">패널 열기<span class="key">Enter</span></div><div class="wp">C:\\프로젝트\\기획</div></div>
    <div class="cap">대기 패널 버튼 {T("WaitingButtonWidth")}×{T("ControlHeight")} · 키 배지 {T("WaitingKeyWidth")}×{T("WaitingKeyHeight")}</div>
   </div>
  </div>
  <div class="row" style="gap:{T("PaneGap")}px;margin-top:14px;flex-wrap:nowrap">
   <div class="pane active"><div class="ph"><span class="chip">01</span><div class="strip"><div class="tab sel">기획</div><div class="tab">검토</div></div><span class="ic add">&#xE710;</span></div>
    <div class="rowi"><img src="icons/folder-small.png">이전 버전<span>2026-12-02</span></div>
    <div class="rowi hov"><img src="icons/pdf-small.png">착수 검토 체크리스트.pdf<span>RowHover</span></div>
    <div class="rowi sel"><img src="icons/hwp-small.png">프로젝트 계획서.hwp<span>SelectionActive</span></div>
    <div class="rowi"><img src="icons/xlsx-small.png">기초자료 목록.xlsx<span>2026-12-01</span></div>
    <div class="cap">활성 패널 · RadiusPane {T("RadiusPane")} · ActiveRing {T("ActiveRing")} · 헤더 {T("PaneHeaderHeight")} · 번호 칩 + 탭(Address, RadiusItem)</div></div>
   <div class="pane"><div class="ph"><span class="chip idle">02</span><b class="single">작업 자료</b><span class="ic add">&#xE710;</span></div>
    <div class="rowi"><img src="icons/folder-small.png">참고 문서<span>2026-12-02</span></div>
    <div class="rowi isel"><img src="icons/docx-small.png">자료 요청 이력.docx<span>SelectionInactive</span></div>
    <div class="rowi"><img src="icons/pdf-small.png">작업 자료 기록.pdf<span>2026-12-01</span></div>
    <div class="scroll"><i></i></div>
    <div class="cap">비활성 패널 · Hairline Line · 번호 칩은 Muted · 그림자 ShadowOffset {T("ShadowOffset")}</div></div>
  </div>
  <div class="status">18개 항목 · 1개 선택 · 프로젝트 계획서.hwp<span>StatusHeight {T("StatusHeight")} · FontCaption · 위 Hairline</span></div>
 </section>
</div>'''


today = datetime.date.today()
page = f'''<!doctype html><html lang="ko"><head><meta charset="utf-8"><title>WinForms 디자인 시스템</title><style>
:root{{--txt:"Segoe UI Variable Text","Segoe UI","Malgun Gothic";--disp:"Segoe UI Variable Display","Segoe UI","Malgun Gothic";--icon:"Segoe Fluent Icons","Segoe MDL2 Assets"}}
*{{box-sizing:border-box}}body{{margin:0;background:#0b0c0e;font-family:var(--txt);width:1760px;-webkit-font-smoothing:auto}}
.top{{padding:26px 34px 16px;color:#e6eaee;display:flex;gap:14px;align-items:center}}.top img{{width:40px}}
.top h1{{margin:0;font:600 24px var(--disp)}}.top p{{margin:4px 0 0;color:#9ca7b4;font-size:12.5px}}
.cols{{display:grid;grid-template-columns:1fr 1fr;gap:16px;padding:0 22px 22px}}
.theme{{background:var(--Background);color:var(--Text);border:1px solid var(--Line);border-radius:14px;padding:20px 22px 24px;font-size:{pt(T("FontBody"))}px}}
h2{{margin:0;font:650 16px var(--disp)}}h2 small{{font:400 11.5px var(--txt);color:var(--Muted);margin-left:8px}}
section{{margin-top:16px}}h3{{margin:0 0 8px;font-size:{pt(T("FontSection"))}px;font-weight:700;color:var(--Muted)}}
.two{{display:grid;grid-template-columns:1fr 1fr;gap:16px}}.row{{display:flex;flex-wrap:wrap;gap:8px}}
.sw{{width:74px}}.sw i{{display:block;height:34px;border-radius:6px;border:1px solid var(--Line)}}.sw b{{display:block;font-size:10.5px;margin-top:4px;font-weight:600;overflow:hidden;text-overflow:ellipsis}}
.sw span{{font:10px Consolas,monospace;color:var(--Muted)}}.sw em{{display:block;font-style:normal;font-size:9.5px;color:var(--Muted)}}
.pc{{display:flex;flex-direction:column;align-items:center;gap:3px;width:64px}}.pc i{{width:52px;height:14px;border-radius:4px}}.pc span{{font-size:10px;color:var(--Muted)}}
.tr{{display:flex;align-items:center;gap:14px;min-height:30px;border-bottom:1px solid var(--Line)}}.tr em{{width:200px;flex:none;font-style:normal;font-size:10.5px;color:var(--Muted)}}.tr em b{{color:var(--Text);font-weight:600}}
.spi{{display:flex;flex-direction:column;align-items:center;gap:3px}}.bar{{height:20px;background:var(--Accent);opacity:.7;border-radius:1px}}small{{font-size:9.5px;color:var(--Muted)}}
.rd{{display:flex;flex-direction:column;align-items:center;gap:3px}}.rd div{{width:40px;height:40px;background:var(--Surface);border:1px solid var(--Line);display:grid;place-items:center;font-size:10.5px;color:var(--Muted)}}
.dims{{border-collapse:collapse;font-size:11px;width:100%}}.dims td{{padding:3px 6px;border-bottom:1px solid var(--Line)}}.dims td:nth-child(even){{font-weight:650;text-align:right;font-variant-numeric:tabular-nums}}.dims td:nth-child(odd){{color:var(--Muted)}}.dims td.mono{{text-align:right;font:11px Consolas,monospace;color:var(--Text)}}
.ic{{font-family:var(--icon);font-size:15px;line-height:1}}.ic.sm{{font-size:10px}}.icn{{width:58px;display:flex;flex-direction:column;align-items:center;gap:4px;padding:6px 0;border-radius:5px;background:var(--Surface)}}.icn .ic{{color:var(--QuietIcon)}}.icn small{{font-size:8.5px;max-width:56px;overflow:hidden;text-overflow:ellipsis;white-space:nowrap}}
.cap{{font-size:10px;color:var(--Muted);margin-top:4px;text-align:center}}
.caption{{height:{px("CaptionHeight")};display:flex;align-items:center;background:var(--Background);border:1px solid var(--Line);border-radius:8px;overflow:hidden}}.logo{{font-family:var(--icon);width:36px;text-align:center;color:var(--Accent)}}.ct{{flex:1;padding-left:4px;color:var(--Muted)}}
.cb{{width:43px;height:{px("CaptionHeight")};display:grid;place-items:center;font-family:var(--icon);font-size:10px;color:var(--Text)}}.cb.close{{background:var(--Hover)}}
.nav{{margin-top:12px;height:{px("NavHeight")};display:flex;align-items:center;gap:0;padding:{pad("NavPadding")};background:var(--Background);border:1px dashed var(--Line);border-radius:6px}}
.addr{{flex:1;min-width:0;height:{px("AddressHeight")};margin:0 6px;display:flex;align-items:center;gap:6px;padding:0 10px 0 6px;background:var(--Address);border:1px solid var(--Line);border-radius:{T("RadiusControl")}px;color:var(--Muted);white-space:nowrap}}
.addr .cur{{color:var(--ProjectAccent)}}.chev{{font-family:var(--icon);font-size:9px;color:var(--Muted)}}
.chip{{font-size:{pt(T("FontChip"))}px;font-weight:700;color:var(--ProjectAccent);background:var(--ChipFill);border-radius:{T("RadiusBadge")}px;padding:{pad("PaneChipPadding")};white-space:nowrap}}.chip.idle{{color:var(--Muted);background:var(--Address)}}
.side{{width:{px("SidebarWidth")};background:var(--Background);padding:{pad("SidebarPadding")};border-right:1px solid var(--Line)}}.sect{{font-size:{pt(T("FontSection"))}px;font-weight:700;color:var(--Muted);padding:10px 10px 6px}}
.place{{width:{px("PlaceWidth")};height:{px("PlaceHeight")};display:flex;align-items:center;gap:10px;padding:0 10px;border-radius:{T("RadiusControl")}px;margin:1px 0}}.place .ic{{color:var(--QuietIcon);width:18px;text-align:center}}
.place small{{margin-left:auto}}.place.hov{{background:var(--Hover)}}.place.act{{background:var(--Selected);color:var(--Accent)}}.place.act .ic{{color:var(--Accent)}}
.tb{{width:{px("ToolButton")};height:{px("ToolButton")};flex:none;display:grid;place-items:center;border-radius:{T("RadiusControl")}px;color:var(--QuietIcon)}}.tb.hov{{background:var(--Hover);color:var(--Text)}}.tb.act{{background:var(--Selected);color:var(--Accent)}}
.tb.foc{{outline:1px dotted var(--Text);outline-offset:-4px}}.tb.dis{{color:var(--Muted);opacity:.55}}
.menu{{margin-top:12px;width:210px;background:var(--Surface);border:1px solid var(--Line);border-radius:{T("RadiusMenu")}px;padding:3px 0;box-shadow:0 8px 20px rgba(0,0,0,.35)}}.mi{{height:28px;margin:1px 4px;padding:0 10px;display:flex;align-items:center;gap:12px;border-radius:{T("RadiusItem")}px}}
.mi:not(.on) span{{margin-left:22px}}.mi.on{{background:var(--Hover)}}.menu hr{{border:0;border-top:1px solid var(--Line);margin:3px 8px}}
.wait{{width:230px;height:150px;background:var(--Surface);border:1px solid var(--Line);border-radius:{T("RadiusPane")}px;display:flex;flex-direction:column;align-items:center;justify-content:center;gap:10px}}
.wb{{width:{px("WaitingButtonWidth")};height:{px("ControlHeight")};border-radius:{T("RadiusControl")}px;background:var(--Address);display:flex;align-items:center;justify-content:center;gap:12px;padding-left:10px}}.key{{border:1px solid var(--Line);border-radius:{T("RadiusBadge")}px;font-size:10.5px;padding:1px 4px;color:var(--Muted)}}.wp{{color:var(--Muted);font-size:11px}}
.pane{{flex:1;min-width:0;background:var(--Surface);border:1px solid var(--Line);border-radius:{T("RadiusPane")}px;box-shadow:0 {T("ShadowOffset")}px 0 rgba(0,0,0,.25);overflow:hidden;position:relative;padding-bottom:6px}}
.pane.active{{border:{T("ActiveRing")}px solid var(--ProjectAccent)}}.ph{{height:{px("PaneHeaderHeight")};background:var(--Surface);border-bottom:1px solid var(--Line);display:flex;align-items:center;gap:6px;padding:{pad("PaneHeaderPadding")}}}
.ph .add{{margin-left:auto;color:var(--QuietIcon);width:26px;text-align:center}}.single{{font-weight:700;padding:0 4px}}.strip{{display:flex;gap:2px}}
.tab{{height:{px("PaneTitleHeight")};display:flex;align-items:center;padding:0 9px;color:var(--Muted);border-radius:{T("RadiusItem")}px}}.tab.sel{{background:var(--Address);color:var(--Text);font-weight:700}}
.rowi{{height:28px;display:flex;align-items:center;gap:7px;padding:0 10px;margin:1px 4px;border-radius:4px}}.rowi img{{width:16px;height:16px}}.rowi span{{margin-left:auto;color:var(--Muted);font-size:11px}}
.rowi.hov{{background:var(--RowHover)}}.rowi.sel{{background:var(--SelectionActive);box-shadow:inset 0 0 0 1px var(--ProjectAccent)}}.rowi.isel{{background:var(--SelectionInactive);box-shadow:inset 0 0 0 1px var(--SelectionIdleEdge)}}
.scroll{{position:absolute;right:3px;top:52px;width:6px;height:60px}}.scroll i{{display:block;width:6px;height:40px;border-radius:3px;background:var(--Muted);opacity:.45}}
.status{{margin-top:10px;height:{px("StatusHeight")};display:flex;align-items:center;justify-content:space-between;padding:{pad("StatusPadding")};color:var(--Muted);font-size:{pt(T("FontCaption"))}px;background:var(--Background);border-top:1px solid var(--Line)}}
.foot{{color:#9ca7b4;font-size:12px;padding:0 34px 24px;line-height:1.6}}
</style></head><body>
<div class="top"><img src="icons/logo.svg"><div><h1>CopyPara · WinForms 디자인 시스템</h1>
<p>design/tokens.json을 그대로 읽어 만든 시트 · {today:%Y-%m-%d} · 앱은 같은 파일에서 src/Tokens.g.cs를 생성한다 · 단위는 96 DPI 논리 px (실제 앱은 DeviceDpi로 배율)</p></div></div>
<div class="cols">{column(True)}{column(False)}</div>
<div class="foot">파생 색은 앱과 같은 Mix·대비 보정 공식으로 계산했다. 프로젝트 기본 색 {named_colors["ProjectDefault"]}은 주소창 배경 대비 {tokens["ContrastTarget"]}:1이 될 때까지 보정되어 ProjectAccent가 된다. 고대비 모드에서는 모든 색이 SystemColors로 바뀌고 DWM 효과는 꺼진다. 파일 목록 행은 실제 앱에서 Windows Shell이 그리며 색 토큰만 받는다.</div>
</body></html>'''

out_dir = Path(args.out)
out_dir.mkdir(parents=True, exist_ok=True)
icons_dir = out_dir / "icons"
if icons_dir.resolve() != (HERE / "icons").resolve():
    shutil.copytree(HERE / "icons", icons_dir, dirs_exist_ok=True)
stem = f"{today:%y%m%d}_{args.name}"
html_path = out_dir / f"{stem}.html"
html_path.write_text(page, encoding="utf-8")
print(html_path)
if args.png:
    from playwright.sync_api import sync_playwright
    with sync_playwright() as p:
        browser = p.chromium.launch()
        pg = browser.new_page(viewport={"width": 1760, "height": 1000})
        pg.goto(html_path.resolve().as_uri())
        pg.wait_for_timeout(300)
        png = out_dir / f"{stem}.png"
        pg.screenshot(path=str(png), full_page=True)
        browser.close()
    print(png)
