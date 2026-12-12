#!/usr/bin/env python3
"""Candado de archivo, equivalente a `flock -o` (macOS no trae flock). Interopera con flock en Linux.

Uso: candado.py [-n | -w SEGUNDOS] ARCHIVO [ORDEN...]
Sin orden, solo comprueba que esté libre. Sale con 75 si no consigue el candado.
"""
import fcntl
import subprocess
import sys
import time

args = sys.argv[1:]
limite = None  # sin -n ni -w, espera lo que haga falta
if args[:1] == ["-n"]:
    limite, args = 0, args[1:]
elif args[:1] == ["-w"]:
    limite, args = float(args[1]), args[2:]
if not args:
    sys.exit(__doc__)

with open(args[0], "a") as archivo:
    inicio = time.monotonic()
    while True:
        try:
            fcntl.flock(archivo, fcntl.LOCK_EX | fcntl.LOCK_NB)
            break
        except BlockingIOError:
            if limite is not None and time.monotonic() - inicio >= limite:
                sys.exit(75)
            time.sleep(1)
    if len(args) > 1:
        r = subprocess.run(args[1:]).returncode  # el hijo no hereda el candado
        sys.exit(r if r >= 0 else 128 - r)
