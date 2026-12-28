#!/usr/bin/env bash
# Corre un comando con la cadena del MySQL compartido de pruebas en el entorno, sin imprimirla ni leerla el agente.
# Uso: con-mysql-pruebas.sh <comando…>   (exporta PLATAFORMA_MYSQL_PRUEBAS y PLATAFORMA_DEMO_MYSQL, puerto 3307 en la Mac)
# La cadena vive fuera del repositorio (~/.config/plataforma/mysql-pruebas.env). Nunca la muestres ni la copies.
set -u
set +x # IT-921: con bash -x no se imprime la cadena; no volver a encender antes del exec
. "$(dirname "$0")/entorno.sh"
for e in "${PLATAFORMA_MYSQL_ENV:-}" "$tmp/mysql-pruebas.env" "$HOME/.config/plataforma/mysql-pruebas.env"; do
  if [ -n "$e" ] && [ -f "$e" ] && [ -O "$e" ]; then . "$e"; break; fi
done
# IT-891 punto 3: un .env creado por root o sudo existe pero no es nuestro; se dice, en vez de fingir que falta.
for e in "${PLATAFORMA_MYSQL_ENV:-}" "$tmp/mysql-pruebas.env" "$HOME/.config/plataforma/mysql-pruebas.env"; do
  if [ -z "${PLATAFORMA_MYSQL_PRUEBAS:-}" ] && [ -n "$e" ] && [ -f "$e" ] && [ ! -O "$e" ]; then echo "El archivo $e es de otro dueño (¿creado con sudo?); cámbialo a tu usuario (chown) o no se usa." >&2; exit 2; fi
done
[ -n "${PLATAFORMA_MYSQL_PRUEBAS:-}" ] || { echo "Falta PLATAFORMA_MYSQL_PRUEBAS (mysql-pruebas.env)." >&2; exit 2; }
if [ "$(uname)" = Darwin ]; then
  [ -n "$(docker ps -q -f name='^mysql-pruebas$' 2>/dev/null)" ] || bash "$herramientas/mysql-pruebas.sh" >&2 || { echo "No se pudo arrancar mysql-pruebas." >&2; exit 2; }
  export PLATAFORMA_MYSQL_PRUEBAS="${PLATAFORMA_MYSQL_PRUEBAS/Port=3306/Port=3307}"
fi
export PLATAFORMA_DEMO_MYSQL="${PLATAFORMA_DEMO_MYSQL:-$PLATAFORMA_MYSQL_PRUEBAS}"
exec "$@"
