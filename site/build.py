#!/usr/bin/env python3
"""Wraps content.html into a standalone index.html for any static host (GitHub Pages, Netlify).
content.html is also published as-is as a Claude artifact preview, which adds its own page skeleton."""
import os
here = os.path.dirname(os.path.abspath(__file__))
body = open(os.path.join(here, "content.html"), encoding="utf-8").read()
head_end = body.index("<style>")
head, rest = body[:head_end], body[head_end:]
style_end = rest.index("</style>") + len("</style>")
style, markup = rest[:style_end], rest[style_end:]
page = ("<!doctype html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\">\n"
        "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1, viewport-fit=cover\">\n"
        "<link rel=\"icon\" href=\"assets/logo.png\">\n" + head + style + "\n</head>\n<body>\n" + markup + "\n</body>\n</html>\n")
open(os.path.join(here, "index.html"), "w", encoding="utf-8").write(page)
print("wrote index.html")
