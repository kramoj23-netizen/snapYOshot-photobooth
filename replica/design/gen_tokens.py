#!/usr/bin/env python3
"""Generate theme files from tokens.json. Standard library only.

    python3 replica/design/gen_tokens.py

Writes, next to tokens.json:
  Stage.xaml   WPF ResourceDictionary for the guest screens
  Desk.xaml    WPF ResourceDictionary for the operator screens
  Shared.xaml  spacing, radius, motion, targets (theme independent)
  tokens.css   CSS custom properties (for the HTML design check page)

Both theme dictionaries use the same colour keys (Brush.Bg, Brush.Accent, ...), so a
control style written once works on both. Type keys differ per theme (stage: Body..Countdown,
desk: Xs..Xl) because guest and operator screens never share text styles.
Re-run after every change to tokens.json, including the rebrand.
"""
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
HEADER = ('<!-- GENERATED from tokens.json by gen_tokens.py. Do not edit by hand. -->\n'
          '<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"\n'
          '                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"\n'
          '                    xmlns:sys="clr-namespace:System;assembly=System.Runtime">\n')


def pascal(name):
    return "".join(p[:1].upper() + p[1:] for p in re.split(r"[-_]", name) if p)


def ms(value):
    n = float(str(value).rstrip("ms"))
    return "0:0:%s" % format(n / 1000.0, ".3f")


def theme_xaml(tokens, theme):
    out = [HEADER]
    for role, hexv in tokens["color"][theme].items():
        key = pascal(role)
        out.append('  <Color x:Key="Color.%s">%s</Color>\n' % (key, hexv.upper()))
        out.append('  <SolidColorBrush x:Key="Brush.%s" Color="{StaticResource Color.%s}" />\n' % (key, key))
    out.append('  <FontFamily x:Key="Font.Sans">pack://application:,,,/Fonts/#Inter, %s</FontFamily>\n'
               % tokens["font"]["sans_fallback"])
    for step, t in tokens["type"][theme].items():
        key = pascal(step)
        out.append('  <sys:Double x:Key="Type.%s.Size">%s</sys:Double>\n' % (key, t["size"]))
        out.append('  <sys:Double x:Key="Type.%s.Line">%s</sys:Double>\n' % (key, t["line"]))
        out.append('  <FontWeight x:Key="Type.%s.Weight">%s</FontWeight>\n' % (key, weight_name(t["weight"])))
    out.append("</ResourceDictionary>\n")
    return "".join(out)


def weight_name(w):
    return {100: "Thin", 200: "ExtraLight", 300: "Light", 400: "Normal", 500: "Medium",
            600: "SemiBold", 700: "Bold", 800: "ExtraBold", 900: "Black"}[int(w)]


def shared_xaml(tokens):
    out = [HEADER]
    for v in tokens["space"]:
        out.append('  <sys:Double x:Key="Space.%s">%s</sys:Double>\n' % (v, v))
        out.append('  <Thickness x:Key="Pad.%s">%s</Thickness>\n' % (v, v))
    for k, v in tokens["radius"].items():
        out.append('  <CornerRadius x:Key="Radius.%s">%s</CornerRadius>\n' % (pascal(k), v))
    for k, v in tokens["motion"].items():
        if k.startswith("_") or k == "ease":
            continue
        out.append('  <Duration x:Key="Motion.%s">%s</Duration>\n' % (pascal(k), ms(v)))
    for k, v in tokens["target"].items():
        if not k.startswith("_"):
            out.append('  <sys:Double x:Key="Target.%s">%s</sys:Double>\n' % (pascal(k), v))
    lay = tokens["layout"]
    for k in ("stage-safe", "desk-sidebar", "desk-header", "desk-content-max"):
        out.append('  <sys:Double x:Key="Layout.%s">%s</sys:Double>\n' % (pascal(k), lay[k]))
    out.append("</ResourceDictionary>\n")
    return "".join(out)


def css(tokens):
    out = ["/* GENERATED from tokens.json by gen_tokens.py. Do not edit by hand. */\n"]
    for theme in ("stage", "desk"):
        out.append('[data-theme="%s"] {\n' % theme)
        for role, hexv in tokens["color"][theme].items():
            out.append("  --color-%s: %s;\n" % (role, hexv))
        for step, t in tokens["type"][theme].items():
            out.append("  --type-%s: %s %spx/%spx var(--font-sans);\n" % (step, t["weight"], t["size"], t["line"]))
        out.append("}\n")
    out.append(":root {\n  --font-sans: Inter, %s;\n" % tokens["font"]["sans_fallback"])
    for v in tokens["space"]:
        out.append("  --space-%s: %spx;\n" % (v, v))
    for k, v in tokens["radius"].items():
        out.append("  --radius-%s: %spx;\n" % (k, v))
    for k, v in tokens["shadow"].items():
        out.append("  --shadow-%s: %s;\n" % (k, v))
    for k, v in tokens["motion"].items():
        if not k.startswith("_"):
            out.append("  --motion-%s: %s;\n" % (k, v))
    for k, v in tokens["target"].items():
        if not k.startswith("_"):
            out.append("  --target-%s: %spx;\n" % (k, v))
    out.append("}\n")
    return "".join(out)


def main():
    path = os.path.join(HERE, "tokens.json")
    with open(path, encoding="utf-8") as f:
        tokens = json.load(f)
    a, b = set(tokens["color"]["stage"]), set(tokens["color"]["desk"])
    shared = {"bg", "surface", "border", "border-input", "text", "text-muted", "accent",
              "on-accent", "danger", "success", "warning", "focus"}
    missing = [(t, r) for t, roles in (("stage", a), ("desk", b)) for r in shared - roles]
    if missing:
        sys.exit("missing roles: %s" % missing)
    files = {
        "Stage.xaml": theme_xaml(tokens, "stage"),
        "Desk.xaml": theme_xaml(tokens, "desk"),
        "Shared.xaml": shared_xaml(tokens),
        "tokens.css": css(tokens),
    }
    for name, text in files.items():
        with open(os.path.join(HERE, name), "w", encoding="utf-8", newline="\n") as f:
            f.write(text)
        print("wrote", name)


if __name__ == "__main__":
    main()
