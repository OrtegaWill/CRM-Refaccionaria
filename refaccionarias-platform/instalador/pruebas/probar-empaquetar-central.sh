#!/usr/bin/env bash
# IT-714 (SPEC-INS-002 §2 y §6, CA-6): el empaquetador del central con un servidor y un portal falsos. Sin dotnet, sin node y sin red.
# Trabaja sobre una copia de instalador/ y de database/migrations, de modo que no toca el repositorio.
set -euo pipefail
AQUI="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"; INST="$(dirname "$AQUI")"; PLAT="$(dirname "$INST")"
T="$(mktemp -d)"; trap 'rm -rf "${T:?}"' EXIT
falla() { echo "FALLA  $*" >&2; exit 1; }
# Copia del árbol: el empaquetador toma de su propia ubicación lo que hay en central/, comun/ y linux/lib/.
mkdir -p "$T/plat/database"; cp -a "$INST" "$T/plat/instalador"; cp -a "$PLAT/database/migrations" "$T/plat/database/migrations"
EMP="$T/plat/instalador/central/empaquetar-central.sh"
mkdir -p "$T/plat/instalador/central/plantillas"; echo "[Unit]" > "$T/plat/instalador/central/plantillas/a.service"
mkdir -p "$T/plat/instalador/central/lib"
srv() { rm -rf "${T:?}/srv"; mkdir -p "$T/srv/es"; printf '#!/bin/sh\necho central\n' > "$T/srv/Plataforma.Anfitrion.Central"; chmod 644 "$T/srv/Plataforma.Anfitrion.Central"; echo '{}' > "$T/srv/appsettings.json"; echo x > "$T/srv/es/a.dll"; }
por() { rm -rf "${T:?}/por"; mkdir -p "$T/por/assets"; echo '<html></html>' > "$T/por/index.html"; echo 'x' > "$T/por/assets/a.js"; }
srv; por
armar() { RC=0; rm -rf "${T:?}/sal"; "$EMP" --version "${V:-1.2.3}" --salida "$T/sal" --servidor "$T/srv" --portal "$T/por" > "$T/s.txt" 2>&1 || RC=$?; }
TAR="$T/sal/plataforma-central-1.2.3-linux-x64.tar.gz"

# AC-1 (CA-6): sale con 0, paquete y suma, disposición exacta y ejecutable en 755.
armar; [ "$RC" -eq 0 ] || { cat "$T/s.txt"; falla "AC-1: debía salir con 0 (rc=$RC)"; }
[ -f "$TAR" ] && [ -f "$TAR.sha256" ] || falla "AC-1: faltan el .tar.gz o el .sha256"
(cd "$T/sal" && sha256sum -c "$(basename "$TAR").sha256" > /dev/null) || falla "AC-1: la suma SHA-256 no coincide"
mkdir "$T/x1"; tar -xzf "$TAR" -C "$T/x1"; R="$T/x1/plataforma-central-1.2.3-linux-x64"
[ "$(ls "$T/x1")" = "plataforma-central-1.2.3-linux-x64" ] || falla "AC-1: el tar debe tener una sola carpeta raíz"
for e in servidor/Plataforma.Anfitrion.Central servidor/appsettings.json portal/index.html portal/assets/a.js VERSION HUELLA MANIFIESTO.sha256 descargas.txt lib/comun.sh lib/cifrado.sh plantillas/a.service; do
  [ -f "$R/$e" ] || falla "AC-1: falta $e en el paquete"
done
[ -d "$R/migraciones" ] && [ -n "$(ls "$R/migraciones")" ] || falla "AC-1: migraciones/ vacía o ausente"
[ "$(cat "$R/VERSION")" = "1.2.3" ] || falla "AC-1: VERSION incorrecta"
[ -x "$R/servidor/Plataforma.Anfitrion.Central" ] || falla "AC-1: el ejecutable no es ejecutable"
perm="$(ls -l "$R/servidor/Plataforma.Anfitrion.Central" | cut -c1-10)"; [ "$perm" = "-rwxr-xr-x" ] || falla "AC-1: el ejecutable debe quedar en 755 y está en $perm"
[ ! -e "$R/empaquetar-central.sh" ] || falla "AC-1: el empaquetador no debe ir en el paquete"
cmp -s "$R/lib/comun.sh" "$INST/linux/lib/comun.sh" && cmp -s "$R/lib/cifrado.sh" "$INST/linux/lib/cifrado.sh" || falla "AC-1: las bibliotecas comunes deben ir sin editar"
[ "$("$INST/comun/huella.sh" "$R")" = "$(cat "$R/HUELLA")" ] || falla "AC-1: HUELLA no corresponde al contenido"

# A-B4b (IT-731): todas las entradas del tar llevan dueño 0/0 (nada de quien armó el paquete). Con GNU tar el listado trae "uid/gid".
if grep -q 'GNU tar' <<< "$(tar --version 2> /dev/null || true)"; then
  [ -n "$(tar -tvzf "$TAR")" ] && [ "$(tar -tvzf "$TAR" | awk '{print $2}' | sort -u)" = "0/0" ] || falla "A-B4b: todas las entradas del tar deben llevar dueño 0/0"
  echo "PASA   A-B4b todas las entradas del tar llevan dueño 0/0"
else echo "OMITE  A-B4b: se necesita GNU tar para listar uid/gid (la CI lo corre)"; fi
# AC-2: nada de la sucursal, del demo, de catálogos, de PowerShell ni de la aplicación web.
lista="$(tar -tzf "$TAR")"
for malo in Plataforma.Anfitrion.Sucursal catalogos/ demo/ wwwroot/; do
  ! grep -q "$malo" <<< "$lista" || falla "AC-2: el tar trae $malo"
done
! grep -q '\.ps1$' <<< "$lista" || falla "AC-2: el tar trae un .ps1"
HUELLA1="$(cat "$R/HUELLA")"

# AC-3: un secreto plantado cancela con 1, dice «secreto» y no deja paquete.
rechaza() {  # descripción
  [ "$RC" -eq 1 ] && grep -q "secreto" "$T/s.txt" || { cat "$T/s.txt"; falla "AC-3: debía salir con 1 y decir «secreto»: $1 (rc=$RC)"; }
  ! ls "$T/sal"/*.tar.gz > /dev/null 2>&1 || falla "AC-3: quedó un .tar.gz con el secreto: $1"
}
srv; echo x > "$T/srv/x.pem"; armar; rechaza "x.pem"
srv; echo 'Plataforma__Fiscal__CfdiExpress__Usuario=a' > "$T/srv/notas.txt"; armar; rechaza "variable CfdiExpress"
srv; echo '{}' > "$T/srv/appsettings.Production.json"; armar; rechaza "appsettings.Production.json"
srv; printf -- '-----BEGIN RSA %s-----\n' 'PRIVATE KEY' > "$T/srv/llave.txt"; armar; rechaza "llave privada en el contenido"
srv; echo 'Plataforma__Secretos__ArchivoDeLlave=/x' > "$T/srv/c.conf"; armar; rechaza "ArchivoDeLlave"
srv; echo x > "$T/srv/.env"; armar; rechaza ".env"
srv; por; echo x > "$T/por/clave.KEY"; armar; rechaza "clave.KEY en el portal"

# AC-3: un enlace simbólico (aunque apunte a una llave) cancela; la exención es solo de lib/comun.sh y lib/cifrado.sh.
srv; por; printf -- '-----BEGIN RSA %s-----\n' 'PRIVATE KEY' > "$T/llave-fuera.txt"; ln -s "$T/llave-fuera.txt" "$T/srv/llave.pem"; armar; rechaza "enlace simbólico a una llave"
srv; por; ln -s /etc/hosts "$T/srv/hosts"; armar; rechaza "enlace simbólico cualquiera"
srv; por; CL="$T/plat/instalador/central/lib"
printf 'Plataforma__Fiscal__CfdiExpress__Activo=true\n' > "$CL/x.sh"; armar; rechaza "secreto en central/lib/x.sh"; rm -f "$CL/x.sh"
printf 'Plataforma__Fiscal__CfdiExpress__Activo=true\n' > "$CL/comun.sh.bak"; armar; rechaza "secreto en lib/comun.sh.bak"; rm -f "$CL/comun.sh.bak"
armar; [ "$RC" -eq 0 ] || { cat "$T/s.txt"; falla "AC-3: sin los secretos plantados debía armarse (rc=$RC)"; }

# AC-4: uso incorrecto sale con 2.
usa2() {  # descripción, argumentos...
  local d="$1"; shift; RC=0; "$EMP" "$@" > "$T/s.txt" 2>&1 || RC=$?
  [ "$RC" -eq 2 ] || { cat "$T/s.txt"; falla "AC-4: $d debía salir con 2 (rc=$RC)"; }
}
srv; por
usa2 "sin --version" --salida "$T/s2" --servidor "$T/srv" --portal "$T/por"
usa2 "versión con espacio" --version 'a b' --salida "$T/s2" --servidor "$T/srv" --portal "$T/por"
usa2 "opción desconocida" --version 1 --salida "$T/s2" --servidor "$T/srv" --portal "$T/por" --raro
usa2 "sin --salida" --version 1 --servidor "$T/srv" --portal "$T/por"
mkdir -p "$T/por-vacio"; usa2 "portal sin index.html" --version 1 --salida "$T/s2" --servidor "$T/srv" --portal "$T/por-vacio"
mkdir -p "$T/srv-vacio"; usa2 "servidor sin ejecutable" --version 1 --salida "$T/s2" --servidor "$T/srv-vacio" --portal "$T/por"
usa2 "opción sin valor" --version
usa2 "--salida que empieza con -" --version 1 --salida -x --servidor "$T/srv" --portal "$T/por"

# AC-5: la misma entrada da la misma HUELLA.
armar; [ "$RC" -eq 0 ] || falla "AC-5: la segunda corrida debía salir con 0"
mkdir "$T/x2"; tar -xzf "$TAR" -C "$T/x2"; [ "$(cat "$T/x2/plataforma-central-1.2.3-linux-x64/HUELLA")" = "$HUELLA1" ] || falla "AC-5: dos corridas con la misma entrada dieron HUELLA distinta"

# AC-6: un archivo nuevo en central/lib/ llega al paquete sin editar el empaquetador.
echo '# nuevo' > "$T/plat/instalador/central/lib/prueba-nueva.sh"
armar; [ "$RC" -eq 0 ] || { cat "$T/s.txt"; falla "AC-6: debía salir con 0"; }
lista="$(tar -tzf "$TAR")"
grep -q '/lib/prueba-nueva.sh$' <<< "$lista" || falla "AC-6: lib/prueba-nueva.sh no llegó al paquete"
grep -q '/lib/comun.sh$' <<< "$lista" || falla "AC-6: se perdió lib/comun.sh"

# AC-7 (opcional, real): con --real, publica de verdad el servidor y compila el portal.
if [ "${1:-}" = "--real" ]; then
  RC=0; "$INST/central/empaquetar-central.sh" --version 0.0.0-real --salida "$T/real" > "$T/real.txt" 2>&1 || RC=$?
  [ "$RC" -eq 0 ] || { tail -30 "$T/real.txt"; falla "AC-7: el empaquetado real debía salir con 0"; }
  mkdir "$T/xr"; tar -xzf "$T"/real/*.tar.gz -C "$T/xr"
  tipo="$(file "$T"/xr/*/servidor/Plataforma.Anfitrion.Central)"; grep -q 'ELF 64-bit.*x86-64' <<< "$tipo" || falla "AC-7: el ejecutable no es ELF x86-64"
  ls "$T"/xr/*/portal/index.html > /dev/null 2>&1 || falla "AC-7: falta portal/index.html"
  echo "PASA   AC-7 con publicación real"
fi
echo "PASA   el empaquetador del central cumple AC-1 a AC-6 (CA-6)"
