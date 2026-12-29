#!/usr/bin/env bash
# IT-1249: las corridas por push a main no se cancelan entre sí.
# Uso: docs/herramientas/probar-concurrencia-ci.sh [carpeta-de-flujos]
# Lee los flujos, evalúa la expresión de cancel-in-progress para cada evento (no compara solo el texto) y sale con 1
# si alguna aserción falla. Una expresión que no sepa evaluar es FALLA. Sin PyYAML; bash 3.2.
set -eu
carpeta="${1:-"$(dirname "$0")/../../.github/workflows"}"

exec python3 -I - "$carpeta" <<'PY'
import os
import re
import sys

sys.stdout.reconfigure(encoding="utf-8")
CARPETA = sys.argv[1]

# Flujos pendientes de la parte B (instalador.yml va después del PR 911). Mientras su línea sea la de antes del cambio,
# el push se informa como PENDIENTE; con cualquier otra expresión se evalúa igual que los demás. La parte B vacía esto.
PENDIENTES = {"instalador": "${{ !inputs.version }}"}

# Literales propios (L4). Valores esperados de cancel-in-progress por evento (AC-1249-1) y línea group: (AC-1249-2).
ESPERADO = {
    "backend": {
        "grupo": "backend-${{ github.event_name }}-${{ github.ref }}-"
                 "${{ github.event.action == 'ready_for_review' && 'listo' || 'cambios' }}",
        "eventos": {"push": False, "pull_request": True, "schedule": False, "workflow_dispatch": False},
    },
    "frontend": {
        "grupo": "frontend-${{ github.ref }}",
        "eventos": {"push": False, "pull_request": True},
    },
    "secretos": {
        "grupo": "secretos-${{ github.ref }}",
        "eventos": {"push": False, "pull_request": True},
    },
    "instalador-central": {
        "grupo": "instalador-central-${{ github.ref }}",
        "eventos": {"push": False, "pull_request": True, "schedule": True, "workflow_dispatch": True},
    },
    "instalador": {
        "grupo": "instalador-${{ inputs.version && 'liberacion-' || '' }}${{ github.ref }}",
        "eventos": {"push": False, "pull_request": True, "schedule": True, "workflow_dispatch": True},
        # Liberación (workflow_call): el evento es el de quien llama.
        "liberacion": {"push": False, "workflow_dispatch": False},
    },
}

SIMBOLOS = re.compile(r"\s*(?:(==|!=|&&|\|\||!|\(|\))|'((?:[^']|'')*)'|([A-Za-z_][A-Za-z0-9_.\-]*))")


class NoSe(Exception):
    pass


def partir(texto):
    partes, i, texto = [], 0, texto.rstrip()
    while i < len(texto):
        m = SIMBOLOS.match(texto, i)
        if not m:
            raise NoSe("símbolo desconocido en " + repr(texto[i:]))
        if m.group(1):
            partes.append(("op", m.group(1)))
        elif m.group(2) is not None:
            partes.append(("cad", m.group(2).replace("''", "'")))
        else:
            partes.append(("nom", m.group(3)))
        i = m.end()
    return partes


def evaluar(expresion, contexto):
    partes = partir(expresion)
    pos = [0]

    def toma(op):
        if pos[0] < len(partes) and partes[pos[0]] == ("op", op):
            pos[0] += 1
            return True
        return False

    def o():
        v = y()
        while toma("||"):
            d = y()
            v = v if v else d
        return v

    def y():
        v = comparacion()
        while toma("&&"):
            d = comparacion()
            v = d if v else v
        return v

    def comparacion():
        v = negacion()
        for op in ("==", "!="):
            if toma(op):
                d = negacion()
                if type(v) is not type(d):
                    raise NoSe("comparación entre tipos distintos")
                iguales = v.lower() == d.lower() if isinstance(v, str) else v == d
                return iguales if op == "==" else not iguales
        return v

    def negacion():
        if toma("!"):
            return not negacion()
        if toma("("):
            v = o()
            if not toma(")"):
                raise NoSe("falta un paréntesis")
            return v
        if pos[0] >= len(partes):
            raise NoSe("expresión incompleta")
        clase, valor = partes[pos[0]]
        pos[0] += 1
        if clase == "cad":
            return valor
        if clase == "nom":
            if valor in ("true", "false"):
                return valor == "true"
            if valor in contexto:
                return contexto[valor]
        raise NoSe("no sé evaluar " + repr(valor))

    resultado = o()
    if pos[0] != len(partes):
        raise NoSe("sobra texto tras la expresión")
    return resultado


def cancela(valor, evento, version):
    if valor in ("true", "false"):
        return valor == "true"
    m = re.fullmatch(r"\$\{\{(.*)\}\}", valor)
    if not m:
        raise NoSe("no es true, false ni una expresión ${{ }}")
    resultado = evaluar(m.group(1), {"github.event_name": evento, "inputs.version": version})
    if not isinstance(resultado, bool):
        raise NoSe("no da verdadero o falso, da " + repr(resultado))
    return resultado


def bloque(lineas, clave, sangria):
    """Líneas con más sangría bajo «clave:», sin vacías ni comentarios. None si la clave no está una sola vez."""
    cabeza = " " * sangria + clave + ":"
    inicios = [i for i, l in enumerate(lineas) if l.rstrip() == cabeza]
    if len(inicios) != 1:
        return None
    dentro = []
    for l in lineas[inicios[0] + 1:]:
        if not l.strip() or l.lstrip().startswith("#"):
            continue
        if len(l) - len(l.lstrip(" ")) <= sangria:
            break
        dentro.append(l.rstrip())
    return dentro


def valor_de(lineas, clave, sangria):
    cabeza = " " * sangria + clave + ": "
    valores = [l[len(cabeza):].strip() for l in lineas or [] if l.startswith(cabeza)]
    if len(valores) != 1:
        return None
    m = re.fullmatch(r"(\$\{\{.*\}\}|[^#]*?)(?:\s+#.*)?", valores[0])
    return m.group(1) if m and not clave == "group" else valores[0]


def lista(valor):
    m = re.fullmatch(r"\[(.*)\]", valor or "")
    return [x.strip() for x in m.group(1).split(",")] if m else None


cuenta = {"PASA": 0, "FALLA": 0, "PENDIENTE": 0}


def informa(estado, texto):
    cuenta[estado] += 1
    print("%-9s %s" % (estado, texto))


def comprueba(ok, texto, detalle):
    informa("PASA" if ok else "FALLA", texto if ok else texto + ": " + detalle)


for flujo, esperado in ESPERADO.items():
    ruta = os.path.join(CARPETA, flujo + ".yml")
    try:
        with open(ruta, encoding="utf-8-sig") as f:
            lineas = f.read().splitlines()
    except OSError:
        informa("FALLA", "AC-1249-1 %s: no se pudo leer %s" % (flujo, ruta))
        continue

    concurrencia = bloque(lineas, "concurrency", 0)
    valor = valor_de(concurrencia, "cancel-in-progress", 2)
    casos = [(evento, None, evento, quiere) for evento, quiere in esperado["eventos"].items()]
    casos += [(evento, "1.2.3", evento + " con inputs.version", quiere)
              for evento, quiere in esperado.get("liberacion", {}).items()]
    for evento, version, nombre, quiere in casos:
        etiqueta = "AC-1249-1 %s %s" % (flujo, nombre)
        if valor is None:
            informa("FALLA", etiqueta + ": no hay un solo cancel-in-progress en concurrency")
            continue
        if nombre == "push" and PENDIENTES.get(flujo) == valor:
            informa("PENDIENTE", etiqueta + ": sigue como antes (parte B, tras el PR 911)")
            continue
        try:
            dio = cancela(valor, evento, version)
        except NoSe as e:
            informa("FALLA", "%s: %s" % (etiqueta, e))
            continue
        comprueba(dio == quiere, "%s: cancel-in-progress = %s" % (etiqueta, str(quiere).lower()),
                  "dio " + str(dio).lower())

    grupo = valor_de(concurrencia, "group", 2)
    comprueba(grupo == esperado["grupo"], "AC-1249-2 %s group: sin cambios" % flujo, "es " + repr(grupo))

    disparos = bloque(lineas, "on", 0) or []
    ramas = valor_de(bloque(disparos, "push", 2), "branches", 4)
    comprueba(lista(ramas) == ["main"], "AC-1249-2 %s push.branches es [main]" % flujo, "es " + repr(ramas))
    tipos = valor_de(bloque(disparos, "pull_request", 2), "types", 4)
    comprueba("ready_for_review" in (lista(tipos) or []),
              "AC-1249-2 %s pull_request.types conserva ready_for_review" % flujo, "es " + repr(tipos))

print("Resumen: %(PASA)d PASA, %(FALLA)d FALLA, %(PENDIENTE)d PENDIENTE" % cuenta)
sys.exit(1 if cuenta["FALLA"] else 0)
PY
