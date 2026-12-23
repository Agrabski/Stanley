#!/usr/bin/env python3
"""Rewrites the texts written straight into .axaml files to go through {l:T '...'} (docs/localisation.md §7):
literal text attributes, Setters of them and wordy StringFormats, adding xmlns:l. Text between tags is only
reported - move it into Content= by hand. The Polish still has to be added to the area's catalogue.

Usage: convert_xaml.py [--dry] file...     (--dry lists what would change and changes nothing)

A one-off for converting the files in untranslated-xaml.txt; delete it when that list is empty."""
import re, sys, html

ATTRS = ['Text', 'Content', 'Header', 'ToolTip.Tip', 'Watermark', 'PlaceholderText', 'AutomationProperties.Name', 'Title', 'Label', 'NoneLabel', 'MoreLabel', 'Description', 'OnContent', 'OffContent', 'AutomationProperties.HelpText']
ATTR_RE = re.compile(r'(?<![\w.:])(' + '|'.join(re.escape(a) for a in ATTRS) + r')="([^"{][^"]*)"')
FMT_RE = re.compile(r"StringFormat='((?:[^'\\]|\\.)*)'")

def has_letter(s):
    return any(c.isalpha() for c in html.unescape(s))

def quote(value):
    v = value.replace('\\', '\\\\').replace("'", "\\'")
    if v.startswith('{'):
        v = '\\' + v
    return "{l:T '" + v + "'}"

def convert(text, keys):
    def attr(m):
        name, value = m.group(1), m.group(2)
        if not has_letter(value):
            return m.group(0)
        keys.append(html.unescape(value))
        return f'{name}="{quote(value)}"'
    text = ATTR_RE.sub(attr, text)
    def setter(m):
        if m.group(1) not in ATTRS or not has_letter(m.group(2)):
            return m.group(0)
        keys.append(html.unescape(m.group(2)))
        return f'<Setter Property="{m.group(1)}" Value="{quote(m.group(2))}"'
    text = re.sub(r'<Setter\s+Property="([\w.]+)"\s+Value="([^"{][^"]*)"', setter, text)
    def fmt(m):
        value = m.group(1)
        if value.startswith('{}'):
            value = value[2:]
        stripped = re.sub(r'\{[^}]*\}', '', value)
        if not has_letter(stripped):
            return m.group(0)
        keys.append(html.unescape(value.replace("\\'", "'")))
        v = value
        if v.startswith('{'):
            v = '\\' + v
        return "StringFormat={l:T '" + v + "'}"
    text = FMT_RE.sub(fmt, text)
    if 'l:T ' in text and 'xmlns:l=' not in text:
        text = re.sub(r'(\n(\s*)xmlns:x="[^"]*")', r'\1\n\2xmlns:l="using:Stanley.Localization"', text, count=1)
    return text

dry = '--dry' in sys.argv
for path in [a for a in sys.argv[1:] if a != '--dry']:
    src = open(path, encoding='utf-8').read()
    keys = []
    out = convert(src, keys)
    if dry:
        for key in keys:
            print(f'{path}: {key!r}')
    elif out != src:
        open(path, 'w', encoding='utf-8').write(out)
    for m in re.finditer(r'>([^<>{}]+)<', re.sub(r'<!--.*?-->', '', src, flags=re.S)):
        if re.search(r'[^\W\d_]{2}', html.unescape(m.group(1))):  # a word; path data never has two letters together
            print(f'{path}: TEXT BETWEEN TAGS, convert by hand: {m.group(1).strip()!r}')
