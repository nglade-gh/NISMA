#!/usr/bin/env python3
"""Générateur de code autonome NISMA → Python ou Julia.

Lit un modèle compilé `.nbd2` (JSON) et produit un projet exécutable sans NetBioDyn :
- `simulate.py` ou `simulate.jl` (runtime autonome, bibliothèque standard seulement) ;
- `README.md` (installation, options, limites) ;
- `requirements.txt` / `Project.toml` et `install.sh` ;
- optionnellement `viewer.html` + `frames/*.ppm` (sortie graphique client HTML).

Options : --language python|julia, --gui none|html|matplotlib, --gpu none|opencl|cuda|wgsl,
--solver declared|rk4 (rk4 = intégration RK4 native pour les ODE d'agents/variables).

Le générateur transpile les formules du `.nbd2` (syntaxe NISMA) vers le langage cible et
implémente le sous-ensemble courant de la sémantique NetBioDyn : grille plate, grains,
propriétés scalaires, comportements (réactions parallèles, actions Move/set/Set(B,M)),
modificateurs, champs (EDP/équations de taux, formules de champ, noyaux Lenia et SmoothLife),
EDO d'agents et de variables globales, mesures (rect/mean). Les constructions non portées sont
signalées dans les avertissements du README et dans le code généré.
"""
from __future__ import annotations

import argparse
import json
import math
import re
import shutil
import textwrap
from pathlib import Path


# ============================================================================
# Lexer / parseur d'expressions NISMA et transpileur
# ============================================================================

TOKEN_RE = re.compile(r"""
    (?P<space>\s+)
  | (?P<number>(?:\d+\.\d*|\.\d+|\d+)(?:[eE][+-]?\d+)?)
  | (?P<string>"(?:\\.|[^"\\])*")
  | (?P<ident>[^\W\d]\w*)
  | (?P<op>==|!=|<=|>=|&&|\|\||[+\-*/%^<>!?:(),.])
""", re.UNICODE | re.VERBOSE)


class ExprError(Exception):
    pass


def tokenize(expr: str):
    tokens = []
    pos = 0
    while pos < len(expr):
        m = TOKEN_RE.match(expr, pos)
        if not m:
            raise ExprError(f"caractère inattendu à {pos} : {expr[pos:pos+20]!r}")
        pos = m.end()
        kind = m.lastgroup
        if kind == "space":
            continue
        tokens.append((kind, m.group(kind)))
    tokens.append(("eof", ""))
    return tokens


class ExprParser:
    def __init__(self, expr: str):
        self.expr = expr
        self.tokens = tokenize(expr)
        self.i = 0

    def peek(self):
        return self.tokens[self.i]

    def take(self):
        tok = self.tokens[self.i]
        self.i += 1
        return tok

    def accept(self, value):
        if self.peek()[1] == value:
            self.i += 1
            return True
        return False

    def expect(self, value):
        if not self.accept(value):
            raise ExprError(f"attendu {value!r}, trouvé {self.peek()[1]!r} dans {self.expr[:80]!r}")

    def parse(self):
        node = self.ternary()
        if self.peek()[0] != "eof":
            raise ExprError(f"texte résiduel {self.peek()[1]!r} dans {self.expr[:80]!r}")
        return node

    def ternary(self):
        cond = self.binary_or()
        if self.accept("?"):
            a = self.ternary()
            self.expect(":")
            b = self.ternary()
            return ("ternary", cond, a, b)
        return cond

    def binary_or(self):
        node = self.binary_and()
        while self.accept("||"):
            node = ("bin", "||", node, self.binary_and())
        return node

    def binary_and(self):
        node = self.equality()
        while self.accept("&&"):
            node = ("bin", "&&", node, self.equality())
        return node

    def equality(self):
        node = self.comparison()
        while self.peek()[1] in ("==", "!="):
            op = self.take()[1]
            node = ("bin", op, node, self.comparison())
        return node

    def comparison(self):
        node = self.additive()
        while self.peek()[1] in ("<", "<=", ">", ">="):
            op = self.take()[1]
            node = ("bin", op, node, self.additive())
        return node

    def additive(self):
        node = self.multiplicative()
        while self.peek()[1] in ("+", "-"):
            op = self.take()[1]
            node = ("bin", op, node, self.multiplicative())
        return node

    def multiplicative(self):
        node = self.unary()
        while self.peek()[1] in ("*", "/", "%"):
            op = self.take()[1]
            node = ("bin", op, node, self.unary())
        return node

    def unary(self):
        if self.peek()[1] in ("+", "-", "!"):
            op = self.take()[1]
            return ("un", op, self.unary())
        return self.power()

    def power(self):
        node = self.primary()
        if self.accept("^"):
            node = ("bin", "^", node, self.unary())
        return node

    def primary(self):
        kind, value = self.take()
        if kind == "number":
            return ("num", float(value) if any(c in value for c in ".eE") else int(value))
        if kind == "string":
            try:
                return ("str", json.loads(value))
            except Exception:
                return ("str", value[1:-1])
        if kind == "ident":
            if value == "true":
                return ("bool", True)
            if value == "false":
                return ("bool", False)
            if self.accept("("):
                args = []
                if not self.accept(")"):
                    while True:
                        args.append(self.ternary())
                        if self.accept(")"):
                            break
                        self.expect(",")
                return ("call", value, args)
            return ("ident", value)
        if value == "(":
            node = self.ternary()
            self.expect(")")
            return node
        raise ExprError(f"symbole inattendu {value!r} dans {self.expr[:80]!r}")


def parse_expr(text: str):
    return ExprParser(str(text)).parse()


def split_top(text: str, separators: str):
    parts, cur, depth, in_string, escape = [], [], 0, False, False
    for ch in str(text):
        if in_string:
            cur.append(ch)
            if escape:
                escape = False
            elif ch == "\\":
                escape = True
            elif ch == '"':
                in_string = False
            continue
        if ch == '"':
            in_string = True
            cur.append(ch)
        elif ch == '(':
            depth += 1
            cur.append(ch)
        elif ch == ')':
            depth -= 1
            cur.append(ch)
        elif depth == 0 and ch in separators:
            parts.append(''.join(cur))
            cur = []
        else:
            cur.append(ch)
    parts.append(''.join(cur))
    return parts


def parse_action_items(text: str):
    """Découpe une chaîne d'actions IR en (nom, [arguments bruts])."""
    items = []
    for piece in split_top(text, ";\n,"):
        piece = piece.strip()
        if not piece or piece.startswith("//"):
            continue
        m = re.match(r"(\w+)\s*\((.*)\)\s*$", piece, re.S)
        if not m:
            items.append((piece.split("(")[0].strip(), [piece]))
            continue
        args = [a.strip() for a in split_top(m.group(2), ",")]
        items.append((m.group(1), args))
    return items


class Transpiler:
    """Traduit une AST d'expression NISMA vers Python ou Julia."""

    def __init__(self, language, field_ids=None, property_names=None, variable_names=None,
                 global_count=False, default_ident=None, warnings=None, action_context=False):
        self.language = language
        self.field_ids = dict(field_ids or {})       # nom -> id
        self.property_names = set(property_names or [])
        self.variable_names = set(variable_names or [])
        self.global_count = global_count
        self.default_ident = default_ident            # 'prop' | 'field' | None
        self.warnings = warnings if warnings is not None else []
        self.action_context = action_context

    def py(self, node, cur="cur"):
        return self.emit(node, cur)

    def emit(self, node, cur="cur"):
        lang = self.language
        kind = node[0]
        if kind == "num":
            v = node[1]
            if isinstance(v, int):
                return str(v)
            return repr(float(v))
        if kind == "bool":
            if lang == "python":
                return "True" if node[1] else "False"
            return "true" if node[1] else "false"
        if kind == "str":
            return json.dumps(node[1], ensure_ascii=False)
        if kind == "ident":
            name = node[1]
            return self.emit_ident(name, cur)
        if kind == "un":
            op = node[1]
            inner = self.emit(node[2], cur)
            if op == "!":
                return f"(not {inner})" if lang == "python" else f"(!({inner}))"
            return f"({op}{inner})"
        if kind == "bin":
            op = node[1]
            a = self.emit(node[2], cur)
            b = self.emit(node[3], cur)
            if op == "^" and node[2] == ("ident", "e"):
                return f"_safe_exp({b})" if lang == "python" else f"exp({b})"
            if op == "&&":
                op = "and" if lang == "python" else "&&"
            elif op == "||":
                op = "or" if lang == "python" else "||"
            elif op == "^":
                op = "**" if lang == "python" else "^"
            return f"({a} {op} {b})"
        if kind == "ternary":
            cond = self.emit(node[1], cur)
            a = self.emit(node[2], cur)
            b = self.emit(node[3], cur)
            return f"({a} if {cond} else {b})" if lang == "python" else f"({cond} ? {a} : {b})"
        if kind == "call":
            return self.emit_call(node[1], node[2], cur)
        raise ExprError(f"nœud inconnu {kind}")

    def emit_ident(self, name, cur):
        lang = self.language
        if name in ("x", "y", "step"):
            return name
        if name == "current":
            return cur
        if name == "e":
            return "math.e" if lang == "python" else "Base.MathConstants.e"
        if name == "PI" or name == "pi":
            return "math.pi" if lang == "python" else "pi"
        if name == "P":
            return "P"
        if name in self.field_ids:
            return f"_fld({self.field_ids[name]}, y, x)"
        if name in self.variable_names:
            return f'VARS.get("{name}", 0.0)' if lang == "python" else f'VARS["{name}"]'
        if name in self.property_names or self.default_ident == "prop":
            return f'_get_p("{name}", y, x)'
        if self.default_ident == "field":
            return f'_get_p("{name}", y, x)'
        self.warnings.append(f"identifiant inconnu dans une formule : {name}")
        return f'_get_p("{name}", y, x)'

    def emit_args(self, args, cur):
        return [self.emit(a, cur) for a in args]

    def field_id_of(self, arg, cur):
        if arg[0] == "ident":
            name = arg[1]
            if name in self.field_ids:
                return str(self.field_ids[name])
            if name.isdigit():
                return name
            raise ExprError(f"champ inconnu : {name}")
        if arg[0] == "num":
            return str(int(arg[1]))
        val = self.emit(arg, cur)
        return val

    def emit_call(self, name, args, cur):
        lang = self.language
        if name == "field":
            if not args:
                raise ExprError("field() sans argument")
            fid = self.field_id_of(args[0], cur)
            if len(args) >= 3:
                dx = self.emit(args[1], cur)
                dy = self.emit(args[2], cur)
                return f"_fld({fid}, y, x, {dx}, {dy})"
            return f"_fld({fid}, y, x)"
        if name in ("laplacian", "gradx", "grady"):
            fid = self.field_id_of(args[0], cur)
            fn = {"laplacian": "_laplacian", "gradx": "_gradx", "grady": "_grady"}[name]
            return f"{fn}({fid}, y, x)"
        if name == "chemotaxis":
            a = self.field_id_of(args[0], cur)
            b = self.field_id_of(args[1], cur)
            chi = self.emit(args[2], cur) if len(args) > 2 else "0.0"
            g0 = self.emit(args[3], cur) if len(args) > 3 else "1.0"
            return f"_chemotaxis({a}, {b}, {chi}, {g0}, y, x)"
        if name == "get":
            if not args:
                return "0.0"
            if len(args) == 1:
                prop = args[0]
                if prop[0] == "str":
                    return f'_get_p({json.dumps(prop[1])}, y, x)'
                if prop[0] == "ident":
                    if prop[1] in self.field_ids:
                        return f"_fld({self.field_ids[prop[1]]}, y, x)"
                    return f'_get_p("{prop[1]}", y, x)'
                return self.emit(prop, cur)
            first, second = args[0], args[1]
            if first[0] == "ident" and first[1] == "P":
                key = second[1] if second[0] == "str" else (second[1] if second[0] == "ident" else None)
                if key is not None:
                    return f'VARS.get({json.dumps(key)}, 0.0)' if lang == "python" else f'VARS[{json.dumps(key)}]'
            if first[0] == "str":
                # get("prop", reactive(n)) ou get("prop", ...)
                key = first[1]
                if key in self.variable_names:
                    return f'VARS.get({json.dumps(key)}, 0.0)' if lang == "python" else f'VARS[{json.dumps(key)}]'
                return f'_get_p({json.dumps(key)}, y, x)'
            if first[0] == "ident":
                key = first[1]
                if key in self.variable_names:
                    return f'VARS.get({json.dumps(key)}, 0.0)' if lang == "python" else f'VARS[{json.dumps(key)}]'
                return f'_get_p("{key}", y, x)'
            return self.emit(first, cur)
        if name == "count":
            if not args:
                return "0"
            first = args[0]
            if first[0] == "num" or (first[0] == "un" and first[1] == "-"):
                grain = first[1] if first[0] == "num" else -int(first[2][1])
            elif first[0] == "ident" and first[1] in self.field_ids:
                grain = self.field_ids[first[1]]
            else:
                grain = None
            if grain is None:
                grain_expr = self.emit(first, cur)
            else:
                grain_expr = str(int(grain))
            if self.global_count:
                return f"_count_global({grain_expr})"
            if len(args) >= 3:
                ax = self.emit(args[1], cur)
                ay = self.emit(args[2], cur)
                return f"_count({grain_expr}, {ay}, {ax})"
            return f"_count({grain_expr}, y, x)"
        if name == "countEmpty":
            return "_count_empty(y, x)"
        if name == "agent":
            if len(args) >= 2:
                ax = self.emit(args[0], cur)
                ay = self.emit(args[1], cur)
                return f"_agent_at({ay}, {ax})"
            return "_agent_at(y, x)"
        if name == "measure":
            if len(args) >= 2 and args[0][0] == "str" and args[1][0] == "str":
                return f"_measure({json.dumps(args[0][1])}, {json.dumps(args[1][1])})"
            return "_measure(*(%s))" % ", ".join(self.emit_args(args, cur))
        if name == "rand":
            return "_rand(" + ", ".join(self.emit_args(args, cur)) + ")"
        if name == "reactive":
            return "None"
        if name in ("min", "max", "abs", "sqrt", "floor", "ceil", "round"):
            f = name
            if lang == "python" and name in ("sqrt", "floor", "ceil"):
                f = "math." + name
            if lang == "julia" and name in ("floor", "ceil"):
                f = name
            return f"{f}(" + ", ".join(self.emit_args(args, cur)) + ")"
        if name in ("ln", "log"):
            f = "math.log" if lang == "python" else "log"
            return f + "(" + ", ".join(self.emit_args(args, cur)) + ")"
        if name in ("sin", "cos", "tan", "exp", "asin", "acos", "atan", "atan2", "hypot"):
            if name == "exp" and lang == "python":
                return "_safe_exp(" + ", ".join(self.emit_args(args, cur)) + ")"
            f = ("math." if lang == "python" else "") + name
            return f + "(" + ", ".join(self.emit_args(args, cur)) + ")"
        if name == "ifelse" and len(args) == 3:
            a = self.emit(args[0], cur); b = self.emit(args[1], cur); c = self.emit(args[2], cur)
            return f"({b} if {a} else {c})" if lang == "python" else f"({a} ? {b} : {c})"
        self.warnings.append(f"fonction inconnue transpilée telle quelle : {name}")
        return name + "(" + ", ".join(self.emit_args(args, cur)) + ")"


# ============================================================================
# Extraction du modèle compilé
# ============================================================================

CSS_COLORS = {
    "lime": (0, 255, 0), "deepPink": (255, 20, 147), "deepskyblue": (0, 191, 255),
    "blueviolet": (138, 43, 226), "dodgerblue": (30, 144, 255), "crimson": (220, 20, 60),
    "hotpink": (255, 105, 180), "grey": (128, 128, 128), "gray": (128, 128, 128),
    "orange": (255, 165, 0), "red": (255, 0, 0), "blue": (0, 0, 255), "green": (0, 128, 0),
    "yellow": (255, 255, 0), "white": (255, 255, 255), "black": (0, 0, 0),
    "magenta": (255, 0, 255), "cyan": (0, 255, 255), "purple": (128, 0, 128),
    "pink": (255, 192, 203), "gold": (255, 215, 0), "violet": (238, 130, 238),
    "brown": (165, 42, 42), "silver": (192, 192, 192), "navy": (0, 0, 128),
    "teal": (0, 128, 128), "olive": (128, 128, 0), "maroon": (128, 0, 0),
    "aqua": (0, 255, 255), "fuchsia": (255, 0, 255), "indigo": (75, 0, 130),
    "coral": (255, 127, 80), "salmon": (250, 128, 114), "turquoise": (64, 224, 208),
    "chocolate": (210, 105, 30), "tomato": (255, 99, 71), "skyblue": (135, 206, 235),
    "steelblue": (70, 130, 180), "forestgreen": (34, 139, 34), "seagreen": (46, 139, 87),
    "goldenrod": (218, 165, 32), "darkslateblue": (72, 61, 139), "darkorange": (255, 140, 0),
}


def color_rgb(name, fallback_seed=0):
    if not name:
        name = "grey"
    key = str(name).replace("-", "").replace("_", "").lower()
    for cname, rgb in CSS_COLORS.items():
        if cname.lower() == key:
            return rgb
    # hallucination évitée : couleur déterministe
    h = hash(str(name)) if fallback_seed is None else 0
    return (60 + (abs(h) % 160), 60 + (abs(h >> 3) % 160), 60 + (abs(h >> 6) % 160))


def parse_scalar_value(raw, default=0.0):
    if raw is None:
        return default
    if isinstance(raw, bool):
        return raw
    if isinstance(raw, (int, float)):
        return raw
    text = str(raw).strip()
    if text.lower() in ("true", "false"):
        return text.lower() == "true"
    try:
        return float(text) if any(c in text for c in ".eE") else int(text)
    except Exception:
        return text.strip('"')


class ModelInfo:
    def __init__(self, data):
        self.data = data or {}
        self.model = self.data.get("model", {}) or {}
        self.simulation = self.data.get("simulation", {}) or {}
        settings = self.simulation.get("settings", {}) or {}
        self.width = int(self.simulation.get("width") or settings.get("customWidth") or settings.get("size") or 100)
        self.height = int(self.simulation.get("height") or settings.get("customHeight") or settings.get("size") or self.width)
        if self.width <= 0:
            self.width = 100
        if self.height <= 0:
            self.height = self.width
        self.warnings = []

        self.fields = []
        for index, fld in enumerate(self.model.get("fields") or []):
            fid = int(fld.get("id", index))
            toric = bool(fld.get("toric", False))
            self.fields.append({
                "id": fid,
                "name": fld.get("name") or f"field{fid}",
                "color": color_rgb(fld.get("color"), None),
                "toric": toric,
                "speed": float(fld.get("speed", 0.0) or 0.0),
                "halfLife": float(fld.get("halfLife", 0.0) or 0.0),
                "opacity": float(fld.get("opacity", 1.0) if fld.get("opacity") is not None else 1.0),
                "formula": fld.get("formula"),
            })
        self.field_by_id = {f["id"]: f for f in self.fields}
        self.field_ids_by_name = {f["name"]: f["id"] for f in self.fields}
        self.fields_by_name = {f["name"]: f for f in self.fields}

        self.grains = []
        for index, grain in enumerate(self.model.get("grains") or []):
            gid = int(grain.get("id", index))
            boundary = grain.get("boundaryConditions") or {}
            toric = True
            if boundary:
                toric = bool(boundary.get("left", False) or boundary.get("right", False) or
                             boundary.get("top", False) or boundary.get("bottom", False))
                # NISMA : boundaryConditions false = paroi fermée ; toutes vraies = torique
                toric = all(bool(boundary.get(k, True)) for k in ("left", "right", "top", "bottom"))
            props = []
            for p in grain.get("properties") or []:
                pname = p.get("name")
                if not pname:
                    continue
                ptype = p.get("type", "double")
                default = parse_scalar_value(p.get("default"), 0.0)
                if ptype == "bool":
                    default = bool(default) if not isinstance(default, str) else default.lower() == "true"
                elif ptype == "string":
                    default = str(p.get("default") or "")
                else:
                    default = float(default) if not isinstance(default, (int, float)) or isinstance(default, bool) else float(default)
                props.append({"name": pname, "type": ptype, "default": default})
            self.grains.append({
                "id": gid,
                "name": grain.get("name") or f"grain{gid}",
                "color": color_rgb(grain.get("color"), None),
                "toric": toric,
                "properties": props,
                "fieldProductions": {int(k): float(v) for k, v in (grain.get("fieldProductions") or {}).items()},
            })
        self.grain_by_id = {g["id"]: g for g in self.grains}
        self.property_names = []
        for g in self.grains:
            for p in g["properties"]:
                if p["name"] not in self.property_names:
                    self.property_names.append(p["name"])
        self.property_defaults = {}
        for g in self.grains:
            for p in g["properties"]:
                self.property_defaults.setdefault(p["name"], p["default"])

        self.variables = []
        for v in self.model.get("variables") or []:
            self.variables.append({"name": v.get("name"), "type": v.get("type", "double"),
                                   "value": v.get("value", "0")})
        self.variable_names = [v["name"] for v in self.variables if v.get("name")]

        self.equation_systems = self.model.get("equationSystems") or []
        self.behaviours = self.model.get("behaviours") or []
        self.modifiers = self.model.get("modifiers") or []
        self.measures = self.model.get("measures") or []

        agents = self.simulation.get("agents") or []
        expected = self.width * self.height
        if len(agents) != expected:
            if len(agents) == 0:
                agents = [-1] * expected
            else:
                self.warnings.append(f"taille de simulation.agents ({len(agents)}) != {expected} : tronçonnée/complétée")
                agents = list(agents[:expected]) + [-1] * max(0, expected - len(agents))
        self.initial_agents = [int(a) if isinstance(a, (int, float)) and int(a) >= 0 else -1 for a in agents]

    def transpiler(self, language="python", **kwargs):
        warnings = self.warnings
        return Transpiler(
            language,
            field_ids=kwargs.get("field_ids", self.field_ids_by_name),
            property_names=kwargs.get("property_names", self.property_names),
            variable_names=kwargs.get("variable_names", self.variable_names),
            global_count=kwargs.get("global_count", False),
            default_ident=kwargs.get("default_ident", "prop"),
            warnings=warnings,
            action_context=kwargs.get("action_context", False),
        )


def py_number(value):
    if isinstance(value, bool):
        return "True" if value else "False"
    if isinstance(value, int):
        return str(value)
    if isinstance(value, float):
        if math.isnan(value) or math.isinf(value):
            return "0.0"
        return repr(value)
    return json.dumps(value, ensure_ascii=False)



# ============================================================================
# Émission Python
# ============================================================================

def safe_name(name):
    return re.sub(r"\W", "_", str(name))


def literal_offset(arg):
    try:
        return int(round(float(str(arg).strip())))
    except Exception:
        return None


def emit_action_lines(info, tr, name, raw_args, lang="python", y="y", x="x", warnings=None):
    """Traduit une action IR en lignes de code ; retourne (lignes, action_non_portee)."""
    warnings = warnings if warnings is not None else info.warnings
    args = raw_args
    def expr(text, cur="0.0"):
        try:
            return tr.emit(parse_expr(str(text)), cur=cur)
        except Exception as error:
            warnings.append(f"expression d'action non transpilée ({name}) : {text!r} ({error})")
            return "0.0"
    if name == "Move":
        dx = literal_offset(args[3]) if len(args) >= 5 else None
        dy = literal_offset(args[4]) if len(args) >= 5 else None
        if dx is None or dy is None:
            dx_expr = expr(args[3]) if len(args) >= 5 else "0"
            dy_expr = expr(args[4]) if len(args) >= 5 else "0"
            return [f"_move_agent({y}, {x}, int({dx_expr}), int({dy_expr}))"], None
        return [f"_move_agent({y}, {x}, {dx}, {dy})"], None
    if name == "set":
        if not args:
            return ["pass"], None
        first = args[0].strip()
        if first == "P":
            key = args[1].strip().strip('"') if len(args) > 1 else "?"
            val = expr(args[2] if len(args) > 2 else "0")
            if lang == "python":
                return [f'VARS[{json.dumps(key)}] = {val}'], None
            return [f'VARS[{json.dumps(key)}] = {val}'], None
        prop = first.strip('"')
        if len(args) >= 4:
            dx = literal_offset(args[1]); dy = literal_offset(args[2])
            val = expr(args[3])
            if dx is not None and dy is not None:
                return [f'_set_p({json.dumps(prop)}, {y} + {dx}, {x} + {dy}, {val})'], None
            dxe = expr(args[1]); dye = expr(args[2])
            return [f'_set_p({json.dumps(prop)}, {y} + int({dxe}), {x} + int({dye}), {val})'], None
        val = expr(args[2] if len(args) > 2 else (args[1] if len(args) > 1 else "0"))
        marker = args[1] if len(args) > 1 else ""
        return [f'_set_p({json.dumps(prop)}, {y}, {x}, {val})'], (
            f"set vers {marker.strip()} approché au pas courant" if ("product" in marker or "created" in marker) else None)
    if name == "Set":
        if len(args) >= 3 and args[0].strip() in ("B", "M"):
            kind = args[0].strip()
            try:
                index = int(args[1].strip())
            except Exception:
                return ["pass"], None
            state = args[2].strip().upper() == "ON"
            target = "BEHAVIOURS" if kind == "B" else "MODIFIERS"
            return [f"{target}[{index}]['enabled'] = {py_number(state)}"], None
        if len(args) >= 3 and args[0].strip() == "E":
            return ["pass"], "Set(E, ...) ignoré"
        return ["pass"], f"Set {' '.join(args)} ignoré"
    if name in ("AddAgent", "AddProduct", "Show", "Select", "Cut", "PasteAndFlush", "Capture",
                "EraseAgent", "SetField", "AddField", "EraseField", "FillField"):
        return ["pass"], f"action {name} non portée"
    warnings.append(f"action inconnue ignorée : {name}({', '.join(args)})")
    return ["pass"], f"action {name} ignorée"


def generate_python(info: ModelInfo, options):
    opts = dict(options)
    warnings = info.warnings
    unsupported_actions = set()
    defs = []
    init_lines = []

    field_ids = info.field_ids_by_name
    tr_field = info.transpiler("python", field_ids=field_ids, default_ident="prop" if info.property_names else "field")

    # --- variables globales
    for idx, var in enumerate(info.variables):
        name = var["name"]
        if not name:
            continue
        try:
            trv = info.transpiler("python", variable_names=info.variable_names, default_ident="prop")
            expr = trv.emit(parse_expr(var["value"]), cur="0.0")
            init_lines.append(f'VARS[{json.dumps(name)}] = {expr}')
        except Exception as error:
            warnings.append(f"variable {name} non évaluée : {error}")
            init_lines.append(f'VARS[{json.dumps(name)}] = 0.0')

    # --- formules de champ (champ.formula)
    field_formulas = []
    for fld in info.fields:
        if not fld.get("formula"):
            continue
        try:
            expr = tr_field.emit(parse_expr(fld["formula"]), cur="cur")
            fname = f"_field_formula_{safe_name(fld['id'])}"
            defs.append(f"def {fname}(y, x):\n    cur = _fld({fld['id']}, y, x)\n    return {expr}\n")
            field_formulas.append(f"({fld['id']}, {fname})")
        except Exception as error:
            warnings.append(f"formule du champ {fld['name']} non transpilée : {error}")

    # --- systèmes d'équations
    field_system_defs = []
    ode_agent_defs = []
    ode_var_defs = []
    kernel_systems = []
    driven_fields = {fld["id"] for fld in info.fields if fld.get("formula")}
    for si, sys in enumerate(info.equation_systems):
        kind = str(sys.get("kind", "field"))
        target = sys.get("target") or {}
        dt = float(sys.get("dt", 1.0) or 1.0)
        substeps = max(1, int(sys.get("substeps", 1) or 1))
        if kind in ("field", "formula", "kernel", "edp", "champ"):
            norm_kind = "formula" if kind in ("formula", "champ") else ("kernel" if kind == "kernel" else "field")
            target_ids = []
            for item in target.get("fields") or []:
                if isinstance(item, int):
                    target_ids.append(item)
                elif isinstance(item, str) and item in field_ids:
                    target_ids.append(field_ids[item])
            if target.get("kind") == "field" and isinstance(target.get("field"), (int, str)):
                item = target["field"]
                target_ids.append(item if isinstance(item, int) else field_ids.get(item, 0))
            if not target_ids and target.get("field") is not None:
                item = target.get("field")
                target_ids.append(item if isinstance(item, int) else field_ids.get(item, 0))
            if not target_ids:
                # cible éventuellement nommée dans state / initial
                names = list((sys.get("initial") or {}).keys()) + [e.get("state") for e in (sys.get("equations") or [])]
                names = [n for n in names if n in field_ids]
                if names:
                    target_ids = [field_ids[names[0]]]
                elif info.fields:
                    target_ids = [info.fields[0]["id"]]
            if not target_ids:
                warnings.append(f"système {sys.get('name')} sans champ cible ignoré")
                continue
            by_name = {f["name"]: f["id"] for f in info.fields if f["id"] in target_ids}
            initial = sys.get("initial") or {}
            if norm_kind == "kernel":
                fid = target_ids[0]
                kernel = sys.get("kernel") or {}
                init_fn = None
                if initial:
                    try:
                        state0 = next(iter(initial))
                        expr = tr_field.emit(parse_expr(initial[state0]), cur="0.0")
                        fname = f"_fs_{si}_init"
                        defs.append(f"def {fname}(y, x):\n    return {expr}\n")
                        init_fn = fname
                    except Exception as error:
                        warnings.append(f"condition initiale du noyau {sys.get('name')} non transpilée : {error}")
                kernel_systems.append(
                    "{ 'kind': 'kernel', 'fid': %d, 'dt': %s, 'substeps': %d, 'kernel': %s, 'initial': %s }"
                    % (fid, py_number(dt), substeps, repr(kernel), init_fn or "None"))
                driven_fields.add(fid)
                continue
            states = []
            init_funcs = []
            for idx, (state_name, expression) in enumerate(initial.items()):
                if state_name not in by_name:
                    warnings.append(f"état initial inconnu du système {sys.get('name')} : {state_name}")
                    continue
                try:
                    expr = tr_field.emit(parse_expr(expression), cur="0.0")
                    fname = f"_fs_{si}_init_{idx}"
                    defs.append(f"def {fname}(y, x):\n    return {expr}\n")
                    init_funcs.append((by_name[state_name], fname))
                except Exception as error:
                    warnings.append(f"initial {state_name} non transpilé : {error}")
            equations = sys.get("equations") or []
            rate_entries = []
            for idx, eq in enumerate(equations):
                state_name = eq.get("state")
                if state_name not in by_name:
                    warnings.append(f"équation {state_name} sans champ cible dans {sys.get('name')}")
                    continue
                fid = by_name[state_name]
                driven_fields.add(fid)
                try:
                    tr_eq = info.transpiler("python", field_ids=field_ids, default_ident="prop")
                    expr = tr_eq.emit(parse_expr(eq.get("rate", "0")), cur="cur")
                    fname = f"_fs_{si}_rate_{idx}"
                    defs.append(f"def {fname}(y, x, cur):\n    return {expr}\n")
                    rate_entries.append((fid, state_name, fname))
                except Exception as error:
                    warnings.append(f"taux {state_name} non transpilé : {error}")
            field_system_defs.append(
                "{{'kind': '{kind}', 'dt': {dt}, 'substeps': {sub}, 'states': [{states}], 'init': [{inits}]}}".format(
                    kind=norm_kind, dt=py_number(dt), sub=substeps,
                    states=", ".join("{'fid': %d, 'name': %s, 'rate': %s}" % (fid, repr(name), fname)
                                     for fid, name, fname in rate_entries),
                    inits=", ".join("(%d, %s)" % (fid, fname) for fid, fname in init_funcs)))
            for fid, _, _ in rate_entries:
                driven_fields.add(fid)
        elif kind == "ode":
            target_kind = str(target.get("kind", "agent"))
            equations = sys.get("equations") or []
            if target_kind == "variables":
                rate_entries = []
                for idx, eq in enumerate(equations):
                    state_name = eq.get("state")
                    if not state_name:
                        continue
                    try:
                        tr_eq = info.transpiler("python", variable_names=info.variable_names,
                                                field_ids=field_ids, global_count=True, default_ident="prop")
                        expr = tr_eq.emit(parse_expr(eq.get("rate", "0")), cur="0.0")
                        fname = f"_vode_{si}_rate_{idx}"
                        defs.append(f"def {fname}():\n    x = 0\n    y = 0\n    return {expr}\n")
                        rate_entries.append((state_name, fname))
                    except Exception as error:
                        warnings.append(f"taux variable {state_name} non transpilé : {error}")
                if rate_entries:
                    ode_var_defs.append(
                        "{'dt': %s, 'substeps': %d, 'states': [%s]}"
                        % (py_number(dt), substeps,
                           ", ".join("(%s, %s)" % (repr(n), f) for n, f in rate_entries)))
            else:
                grain = target.get("grain", 0)
                try:
                    grain = int(grain)
                except Exception:
                    grain = 0
                state_names = [eq.get("state") for eq in equations if eq.get("state")]
                rate_entries = []
                all_props = set(info.property_names) | set(target.get("properties") or []) | set(state_names)
                for idx, eq in enumerate(equations):
                    state_name = eq.get("state")
                    if not state_name:
                        continue
                    try:
                        tr_eq = info.transpiler("python", field_ids=field_ids,
                                                property_names=all_props, default_ident="prop")
                        expr = tr_eq.emit(parse_expr(eq.get("rate", "0")), cur="cur")
                        fname = f"_aode_{si}_rate_{idx}"
                        defs.append(f"def {fname}(y, x, cur):\n    return {expr}\n")
                        rate_entries.append((state_name, fname))
                    except Exception as error:
                        warnings.append(f"taux agent {state_name} non transpilé : {error}")
                if rate_entries:
                    ode_agent_defs.append(
                        "{'grain': %d, 'dt': %s, 'substeps': %d, 'states': [%s]}"
                        % (grain, py_number(dt), substeps,
                           ", ".join("(%s, %s)" % (repr(n), f) for n, f in rate_entries)))

    # --- comportements
    behaviour_defs = []
    for bi, b in enumerate(info.behaviours):
        reactive = b.get("mainReactiveId")
        product = b.get("mainProductId")
        reactive = None if reactive is None or int(reactive) < 0 else int(reactive)
        product = None if product is None or int(product) < 0 else int(product)
        prob = float(b.get("probability", 1.0) if b.get("probability") is not None else 1.0)
        enabled = bool(b.get("enabled", True))
        enabled = bool(b.get("enabled", True)) if "enabled" in b else True
        try:
            tr_b = info.transpiler("python", field_ids=field_ids, default_ident="prop")
            expr = tr_b.emit(parse_expr(b.get("formula") or "true"), cur="0.0")
            fname = f"_beh_{bi}_formula"
            defs.append(f"def {fname}(y, x):\n    return {expr}\n")
        except Exception as error:
            warnings.append(f"formule du comportement {b.get('name')} non transpilée : {error}")
            fname = f"_beh_{bi}_formula"
            defs.append(f"def {fname}(y, x):\n    return False\n")
        action_name = "None"
        if b.get("actions"):
            tr_a = info.transpiler("python", field_ids=field_ids, default_ident="prop", action_context=True)
            lines = []
            for act_name, act_args in parse_action_items(b["actions"]):
                code_lines, unsupported = emit_action_lines(info, tr_a, act_name, act_args)
                if unsupported:
                    unsupported_actions.add(unsupported)
                lines.extend("    " + line for line in code_lines)
            if lines:
                aname = f"_beh_{bi}_actions"
                defs.append(f"def {aname}(y, x):\n" + "\n".join(lines) + "\n")
                action_name = aname
        behaviour_defs.append(
            "{'name': %s, 'reactive': %s, 'product': %s, 'prob': %s, 'enabled': %s, 'formula': %s, 'actions': %s}"
            % (repr(b.get("name") or f"b{bi}"),
               "None" if reactive is None else str(reactive),
               "None" if product is None else str(product),
               py_number(prob), py_number(enabled), fname, action_name))

    # --- modificateurs
    modifier_defs = []
    for mi, m in enumerate(info.modifiers):
        try:
            tr_m = info.transpiler("python", field_ids=field_ids, default_ident="prop")
            expr = tr_m.emit(parse_expr(m.get("formula") or "true"), cur="0.0")
            fname = f"_mod_{mi}_formula"
            defs.append(f"def {fname}():\n    x = 0\n    y = 0\n    return {expr}\n")
        except Exception as error:
            warnings.append(f"condition du modificateur {m.get('name')} non transpilée : {error}")
            fname = f"_mod_{mi}_formula"
            defs.append(f"def {fname}():\n    return False\n")
        action_name = "None"
        if m.get("actions"):
            tr_a = info.transpiler("python", field_ids=field_ids, default_ident="prop", action_context=True)
            lines = []
            for act_name, act_args in parse_action_items(m["actions"]):
                code_lines, unsupported = emit_action_lines(info, tr_a, act_name, act_args, y="0", x="0")
                if unsupported:
                    unsupported_actions.add(unsupported)
                lines.extend("    " + line for line in code_lines)
            if lines:
                aname = f"_mod_{mi}_actions"
                defs.append(f"def {aname}():\n" + "\n".join(lines) + "\n")
                action_name = aname
        modifier_defs.append(
            "{'name': %s, 'enabled': %s, 'formula': %s, 'actions': %s}"
            % (repr(m.get("name") or f"m{mi}"), py_number(bool(m.get("enabled", True))), fname, action_name))

    # --- mesures
    measure_defs = []
    for m in info.measures:
        mname = m.get("name")
        if not mname:
            continue
        shapes = m.get("shapes") or []
        rect = None
        for shape in shapes:
            if shape.get("type") == "rect":
                rect = (float(shape.get("x1", 0)), float(shape.get("y1", 0)),
                        float(shape.get("x2", info.width - 1)), float(shape.get("y2", info.height - 1)),
                        bool(shape.get("fill", True)))
                break
        for prop in m.get("properties") or []:
            pname = prop.get("property")
            if not pname:
                continue
            measure_defs.append(
                "{'measure': %s, 'key': %s, 'prop': %s, 'op': %s, 'rect': %s}"
                % (repr(mname), repr(prop.get("name") or pname), repr(pname),
                   repr(prop.get("operation") or "mean"), repr(rect)))

    # --- champs transportés (non pilotés)
    transport_fields = []
    for fld in info.fields:
        if fld["id"] in driven_fields:
            continue
        productions = {}
        for grain in info.grains:
            if fld["id"] in grain["fieldProductions"]:
                productions[str(grain["id"])] = grain["fieldProductions"][fld["id"]]
        if fld["speed"] or fld["halfLife"] or productions:
            transport_fields.append(
                "{'fid': %d, 'speed': %s, 'halfLife': %s, 'productions': %s}"
                % (fld["id"], py_number(fld["speed"]), py_number(fld["halfLife"]), repr(productions)))

    stars = {
        "width": info.width, "height": info.height,
        "model_name": json.dumps(info.model.get("name") or info.data.get("model", {}).get("name") or "modele"),
        "initial_agents": repr(info.initial_agents),
        "field_ids": "[" + ", ".join(str(f["id"]) for f in info.fields) + "]",
        "field_colors": repr({str(f["id"]): list(f["color"]) for f in info.fields}),
        "field_toric": repr({str(f["id"]): f["toric"] for f in info.fields}),
        "field_opacity": repr({str(f["id"]): f["opacity"] for f in info.fields}),
        "field_names": repr({str(f["id"]): f["name"] for f in info.fields}),
        "grain_colors": repr({str(g["id"]): list(g["color"]) for g in info.grains}),
        "grain_toric": repr({str(g["id"]): g["toric"] for g in info.grains}),
        "grain_names": repr({str(g["id"]): g["name"] for g in info.grains}),
        "prop_defaults": repr(info.property_defaults),
        "grain_defaults": repr({str(g["id"]): {p["name"]: p["default"] for p in g["properties"]} for g in info.grains}),
        "field_formulas": "[" + ", ".join(field_formulas) + "]",
        "field_systems": "[\n    " + ",\n    ".join(field_system_defs + kernel_systems) + "\n]",
        "ode_agents": "[\n    " + ",\n    ".join(ode_agent_defs) + "\n]",
        "ode_vars": "[\n    " + ",\n    ".join(ode_var_defs) + "\n]",
        "behaviours": "[\n    " + ",\n    ".join(behaviour_defs) + "\n]",
        "modifiers": "[\n    " + ",\n    ".join(modifier_defs) + "\n]",
        "measures": "[\n    " + ",\n    ".join(measure_defs) + "\n]",
        "transport_fields": "[\n    " + ",\n    ".join(transport_fields) + "\n]",
        "defs": "\n".join(defs),
        "init_vars": "\n    ".join(init_lines) if init_lines else "pass",
        "gui": opts.get("gui", "none"),
        "gpu": opts.get("gpu", "none"),
        "solver": opts.get("solver", "declared"),
        "steps": int(opts.get("steps", 50)),
    }
    if unsupported_actions:
        info.warnings.append("actions non portées : " + "; ".join(sorted(unsupported_actions)))
    if opts.get("gpu", "none") != "none":
        info.warnings.append(f"option GPU={opts.get('gpu')} acceptée mais non implémentée dans ce runtime : repli CPU")
    from pathlib import Path as _Path
    template_path = _Path(__file__).resolve().parent / "nisma_templates" / "runtime_py.py.tmpl"
    runtime = template_path.read_text(encoding="utf-8")
    for key, value in stars.items():
        runtime = runtime.replace("@@" + key + "@@", str(value))
    return runtime


# ============================================================================
# README, installation et écriture du projet
# ============================================================================

def build_readme(info, options, warnings, language):
    model_name = info.model.get("name") or "modele"
    gui = options.get("gui", "none")
    gpu = options.get("gpu", "none")
    solver = options.get("solver", "declared")
    lines = []
    lines.append(f"# Simulation autonome — {model_name}")
    lines.append("")
    lines.append(f"Code généré par **NISMA / PAUL** ({'Python' if language == 'python' else 'Julia'}), "
                 "sans moteur NetBioDyn ni NetBioDyn Forever.")
    lines.append("")
    lines.append("## Fichiers")
    lines.append("")
    if language == "python":
        lines.append("- `simulate.py` — simulation autonome (bibliothèque standard Python uniquement) ;")
        lines.append("- `requirements.txt` — aucune dépendance obligatoire (matplotlib/Pillow en option pour l'affichage intégré) ;")
    else:
        lines.append("- `simulate.jl` — simulation autonome (bibliothèques standard Julia uniquement) ;")
        lines.append("- `Project.toml` — projet Julia sans dépendance externe ;")
    lines.append("- `install.sh` — vérification/installation de l'environnement ;")
    if gui == "html":
        lines.append("- `viewer.html` — client HTML séparé (images PPM + manifest) ;")
    lines.append(f"- `model.nbd2` — modèle compilé d'origine (référence).")
    lines.append("")
    lines.append("## Installation")
    lines.append("")
    if language == "python":
        lines.append("Python 3.10 ou plus récent, sans paquet externe obligatoire :")
        lines.append("")
        lines.append("```bash")
        lines.append("sh install.sh")
        lines.append("python3 simulate.py --steps 50 --seed 1 --out output --quiet")
        lines.append("```")
        lines.append("")
        lines.append("Pour l'affichage intégré (`--gui matplotlib`) : `pip install matplotlib pillow`.")
        lines.append("")
    else:
        lines.append("Julia 1.9 ou plus récent ; le projet n'utilise que la bibliothèque standard :")
        lines.append("")
        lines.append("```bash")
        lines.append("sh install.sh")
        lines.append("julia --project=. simulate.jl --steps 50 --seed 1 --out output --quiet")
        lines.append("```")
        lines.append("")
    lines.append("## Options de génération retenues")
    lines.append("")
    lines.append(f"- sortie graphique : **{gui}**"
                 + (" (client HTML séparé : lancer `python3 -m http.server 8000` puis ouvrir `viewer.html`)" if gui == "html" else "")
                 + (" (fenêtre matplotlib)" if gui == "matplotlib" else "")
                 + (" (aucune image)" if gui == "none" else ""));
    lines.append(f"- accélération GPU demandée : **{gpu}**" + (" (repli CPU : aucun noyau GPU n'est émis par cette version)" if gpu != "none" else ""));
    lines.append(f"- solveur : **{solver}**"
                 + (" (Euler explicite du modèle pour les champs ; Euler pour les ODE)" if solver == "declared" else
                    " (RK4 natif généré pour les ODE ; Euler pour les champs)"));
    lines.append("")
    lines.append("## Sémantique portée")
    lines.append("")
    lines.append("- grille plate, agents par grain, propriétés scalaires, héritage de grains non porté ;")
    lines.append("- comportements : formules, réactions parallèles (naissance/mort), actions `Move`, `set`, "
                 "`Set(B/M, …)` ; les actions de dessin (`Show`, `Select`, `Cut`, `PasteAndFlush`, `Capture`, "
                 "`AddAgent`, `AddProduct`) sont ignorées et signalées ;")
    lines.append("- champs : équations de taux (`field`/`edp`), formules de champ, noyaux Lenia et SmoothLife, "
                 "transport intégré (diffusion, demi-vie, productions) pour les champs non pilotés ;")
    lines.append("- systèmes `ode` sur agents et variables globales, mesures rectangulaires `mean/min/max/sum` ;")
    lines.append("- générateur aléatoire global graine fixe : statistiquement comparable, pas bit à bit au moteur NetBioDyn ;")
    lines.append("- `chemotaxis(...)` est approché par `chi * (n*laplacian(c) + grad(n).grad(c)/(1+(|grad c|/g0)^2))` ;")
    lines.append("")
    lines.append("## Limites / avertissements pour ce modèle")
    lines.append("")
    if warnings:
        for warning in sorted(set(warnings)):
            lines.append(f"- {warning}")
    else:
        lines.append("- aucun avertissement de transposition.")
    lines.append("")
    lines.append("## Sorties")
    lines.append("")
    lines.append("- `output/result.json` — comptes d'agents, min/max/moyenne des champs, variables globales ;")
    if gui in ("html", "matplotlib"):
        lines.append("- `output/frames/frame_*.ppm` et `output/manifest.json` — images des pas échantillonnés.")
    lines.append("")
    return "\n".join(lines)


def write_project(model_data, options, outdir):
    language = options.get("language", "python")
    outdir = Path(outdir)
    outdir.mkdir(parents=True, exist_ok=True)
    info = ModelInfo(model_data)
    if language == "python":
        code = generate_python(info, options)
        filename = "simulate.py"
    elif language == "julia":
        code = generate_julia(info, options)
        filename = "simulate.jl"
    else:
        raise SystemExit(f"langage inconnu : {language}")
    (outdir / filename).write_text(code, encoding="utf-8")
    (outdir / "README.md").write_text(build_readme(info, options, info.warnings, language), encoding="utf-8")
    (outdir / "model.nbd2").write_text(json.dumps(model_data, ensure_ascii=False, indent=2), encoding="utf-8")
    templates = Path(__file__).resolve().parent / "nisma_templates"
    if language == "python":
        (outdir / "requirements.txt").write_text(
            "# Aucune dépendance obligatoire : simulate.py n'utilise que la bibliothèque standard.\n"
            "# Optionnel, pour --gui matplotlib :\n# matplotlib>=3.7\n# pillow>=10.0\n", encoding="utf-8")
        install = """#!/bin/sh
set -e
command -v python3 >/dev/null 2>&1 || { echo "python3 introuvable"; exit 1; }
python3 -c 'import sys; assert sys.version_info >= (3, 10)' || { echo "Python 3.10+ requis"; exit 1; }
echo "Environnement Python prêt (bibliothèque standard uniquement)."
"""
    else:
        (outdir / "Project.toml").write_text(
            'name = "SimulationNisma"\nuuid = "00000000-0000-4000-8000-000000000000"\nversion = "0.1.0"\n\n[deps]\n',
            encoding="utf-8")
        install = """#!/bin/sh
set -e
command -v julia >/dev/null 2>&1 || { echo "julia introuvable"; exit 1; }
echo "Environnement Julia prêt (bibliothèques standard uniquement)."
"""
    (outdir / "install.sh").write_text(install, encoding="utf-8")
    try:
        (outdir / "install.sh").chmod(0o755)
    except Exception:
        pass
    if options.get("gui", "none") == "html":
        shutil.copyfile(templates / "viewer.html", outdir / "viewer.html")
    return info


def main(argv=None):
    parser = argparse.ArgumentParser(description="Génère un projet de simulation autonome Python ou Julia depuis un .nbd2 NISMA")
    parser.add_argument("--model", required=True, help="modèle compilé .nbd2")
    parser.add_argument("--language", choices=["python", "julia"], default="python")
    parser.add_argument("--out", required=True, help="dossier de sortie")
    parser.add_argument("--gui", choices=["none", "html", "matplotlib"], default="none")
    parser.add_argument("--gpu", choices=["none", "opencl", "cuda", "wgsl"], default="none")
    parser.add_argument("--solver", choices=["declared", "rk4"], default="declared")
    parser.add_argument("--steps", type=int, default=50)
    args = parser.parse_args(argv)
    model_path = Path(args.model)
    if not model_path.is_file():
        raise SystemExit(f"modèle introuvable : {model_path}")
    data = json.loads(model_path.read_text(encoding="utf-8"))
    options = {"language": args.language, "gui": args.gui, "gpu": args.gpu,
               "solver": args.solver, "steps": args.steps}
    write_project(data, options, args.out)
    print(f"OK {args.language} : {args.out}")


if __name__ == "__main__":
    import sys as _sys
    _sys.setrecursionlimit(100000)
    main()
