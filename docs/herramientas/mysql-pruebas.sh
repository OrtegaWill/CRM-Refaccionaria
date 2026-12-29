#!/usr/bin/env bash
# MySQL solo para pruebas, en memoria (IT-593). Aparte del de desarrollo (mysql-refac): sus datos se pierden al detenerlo,
# que es lo que se quiere. Usa la misma clave de root que la cadena de ~/.config/plataforma/mysql-pruebas.env, sin mostrarla.
# Uso: mysql-pruebas.sh [detener | limpiar]. Arranque con candado (dos agentes no lo arrancan a la vez) e idempotente.
# limpiar: borra solo las bases pl_* con más de 6 h y sin conexiones activas. Mientras esté arriba, probar.sh lo usa solo.
set -eu
set +x # IT-921: con bash -x no se imprime la cadena ni la clave derivada
. "$(dirname "$0")/entorno.sh"
if [ "${1:-}" = limpiar ]; then
  [ -n "$(docker ps -q -f name='^mysql-pruebas$')" ] || { echo "mysql-pruebas no está arriba"; exit 0; }
  q="select s.schema_name from information_schema.schemata s where s.schema_name like 'pl\\_%' \
 and coalesce((select min(create_time) from information_schema.tables t where t.table_schema=s.schema_name), now() - interval 7 hour) < now() - interval 6 hour \
 and not exists (select 1 from information_schema.processlist p where p.db=s.schema_name)"
  n=0
  for b in $(docker exec -e Q="$q" mysql-pruebas sh -c 'MYSQL_PWD=$MYSQL_ROOT_PASSWORD mysql -uroot -h127.0.0.1 -N -e "$Q"'); do
    docker exec -e B="$b" mysql-pruebas sh -c 'MYSQL_PWD=$MYSQL_ROOT_PASSWORD mysql -uroot -h127.0.0.1 -e "drop database \`$B\`"' && n=$((n+1))
  done
  echo "bases pl_* borradas: $n"; exit 0
fi
if [ "${1:-}" != detener ] && [ "${MYSQL_PRUEBAS_CON_CANDADO:-}" != 1 ]; then
  MYSQL_PRUEBAS_CON_CANDADO=1 exec python3 -I "$herramientas/candado.py" -w 300 "$tmp/mysql-pruebas.lock" bash "$0" "$@"
fi
if [ "${1:-}" = detener ]; then docker rm -f mysql-pruebas >/dev/null; echo detenido; exit 0; fi
if [ -n "$(docker ps -q -f name='^mysql-pruebas$')" ]; then echo "ya está arriba"; exit 0; fi
docker rm mysql-pruebas >/dev/null 2>&1 || true
. "$HOME/.config/plataforma/mysql-pruebas.env"
MYSQL_ROOT_PASSWORD="$(printf '%s' "$PLATAFORMA_MYSQL_PRUEBAS" | tr ';' '\n' | grep -iE '^ *(password|pwd) *=' | head -1 | cut -d= -f2-)"
export MYSQL_ROOT_PASSWORD
docker run -d --name mysql-pruebas -p 127.0.0.1:3307:3306 -e MYSQL_ROOT_PASSWORD --tmpfs /var/lib/mysql:rw,size=3g mysql:8.4 \
  --skip-log-bin --innodb-doublewrite=OFF --innodb-flush-log-at-trx-commit=0 --innodb-flush-method=nosync \
  --performance-schema-accounts-size=0 --performance-schema-users-size=0 --performance-schema-hosts-size=0 \
  --innodb-buffer-pool-size=256M --max-connections=1000 >/dev/null
limite=$(( $(date +%s) + 120 ))
until docker exec mysql-pruebas sh -c 'MYSQL_PWD=$MYSQL_ROOT_PASSWORD mysql -uroot -h127.0.0.1 -N -e "select 1"' >/dev/null 2>&1; do
  if [ "$(date +%s)" -ge "$limite" ]; then echo "No respondió en 120 s; revisa 'docker logs mysql-pruebas'." >&2; exit 1; fi
  sleep 2
done
echo "arriba en 127.0.0.1:3307"
