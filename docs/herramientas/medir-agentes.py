#!/usr/bin/env python3
"""Mide el consumo de tokens por agente, rol y modelo (DEC-151 y DEC-152).

Uso: python3 docs/herramientas/medir-agentes.py <carpeta-del-proyecto-en-.claude/projects> <desde UTC> [hasta UTC]
Ejemplo: ... 2026-12-03T00:00 2026-12-06T00:00
El peso es relativo (precio aproximado por modelo); sirve para comparar, no es una factura.
No imprime contenido de las conversaciones.
"""
import collections, glob, json, os, sys

PESO = {'fable': (10, 50), 'opus': (5, 25), 'sonnet': (3, 15), 'haiku': (1, 5)}
CAMPOS = {'cr': 'cache_read_input_tokens', 'cw': 'cache_creation_input_tokens',
          'ent': 'input_tokens', 'sal': 'output_tokens'}


def familia(modelo):
    return next((k for k in PESO if k in (modelo or '')), None)


def leer(archivo, desde, hasta):
    vistos = {}
    for linea in open(archivo, errors='ignore'):
        try:
            d = json.loads(linea)
        except ValueError:
            continue
        if d.get('type') != 'assistant' or not desde <= (d.get('timestamp') or '') < hasta:
            continue
        m = d.get('message') or {}
        if m.get('usage') and familia(m.get('model')):
            vistos[m.get('id')] = (familia(m['model']), m['usage'])
    return vistos


def main():
    base, desde = sys.argv[1], sys.argv[2]
    hasta = sys.argv[3] if len(sys.argv) > 3 else '9999'
    partes, filas, modelos = collections.Counter(), [], collections.Counter()
    for f in glob.glob(os.path.join(base, '**', '*.jsonl'), recursive=True):
        nombre = os.path.basename(f)[:-6]
        rol = nombre if '/subagents/' in f else 'COORDINADOR ' + nombre[:8]
        pasos = leer(f, desde, hasta)
        if not pasos:
            continue
        peso = ctx = maximo = 0
        for fam, u in pasos.values():
            e, s = PESO[fam]
            v = {k: u.get(c) or 0 for k, c in CAMPOS.items()}
            p = {'releer': v['cr'] * e * .1, 'cargar': v['cw'] * e * 1.25 + v['ent'] * e, 'escribir': v['sal'] * s}
            partes.update(p)
            t = sum(p.values())
            peso += t
            modelos[('coordinador ' if rol.startswith('COORD') else '') + fam] += t
            c = v['cr'] + v['cw'] + v['ent']
            ctx += c
            maximo = max(maximo, c)
        filas.append((peso, rol, '/'.join(sorted({x[0] for x in pasos.values()})), len(pasos), ctx / len(pasos), maximo))
    total = sum(partes.values())
    if not total:
        sys.exit('Sin datos en ese periodo')
    n = sum(f[3] for f in filas)
    print(f'Pasos: {n} · historial promedio: {sum(f[3] * f[4] for f in filas) / n / 1e3:.0f}k · peso total: {total / 1e6:.0f}')
    print('Partes: ' + ' · '.join(f'{k} {100 * v / total:.0f} %' for k, v in partes.most_common()))
    print('Modelos: ' + ' · '.join(f'{k} {100 * v / total:.0f} %' for k, v in modelos.most_common()))
    print(f'Agentes que pasaron de 150k: {sum(f[5] > 150e3 for f in filas)} de {len(filas)}')
    for peso, rol, fam, pasos, prom, maximo in sorted(filas, reverse=True)[:15]:
        print(f'{100 * peso / total:5.1f} %  {rol[:26]:26} {fam:14} pasos={pasos:4} promedio={prom / 1e3:4.0f}k máximo={maximo / 1e3:4.0f}k')


main()
