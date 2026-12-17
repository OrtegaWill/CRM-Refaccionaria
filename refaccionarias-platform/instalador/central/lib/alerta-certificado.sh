#!/usr/bin/env bash
# Alerta de vencimiento del certificado del central (SPEC-INS-002 §2, DEC-289 D2, IT-717). Se carga con "source" desde instalar.sh
# (y desde actualizar_central). Devuelve distinto de 0 ante un problema y NUNCA hace exit.

configurar_alerta_certificado() {
  local unidad temporizador recargar=0
  if [ ! -f "$CARPETA/alerta-certificado.sh" ]; then
    aviso "Falta $CARPETA/alerta-certificado.sh: el paquete no trae la alerta del certificado."
    return 1
  fi
  unidad="$(llenar "$PAQUETE/plantillas/alerta-certificado.service" "SERVICIO=$SERVICIO" "CARPETA=$CARPETA" "UNIDAD_CADDY=$UNIDAD_CADDY")"
  temporizador="$(llenar "$PAQUETE/plantillas/alerta-certificado.timer" "SERVICIO=$SERVICIO")"
  escribir_si_cambia "/etc/systemd/system/$SERVICIO-alerta-certificado.service" 644 root:root "$unidad" && recargar=1
  escribir_si_cambia "/etc/systemd/system/$SERVICIO-alerta-certificado.timer" 644 root:root "$temporizador" && recargar=1
  [ "$recargar" = 0 ] || systemctl daemon-reload
  systemctl enable "$SERVICIO-alerta-certificado.timer" > /dev/null 2>&1
  if [ "$recargar" = 1 ] || ! systemctl is-active --quiet "$SERVICIO-alerta-certificado.timer"; then systemctl restart "$SERVICIO-alerta-certificado.timer"; fi
  info "Alerta diaria del certificado (14 días o menos) en registro/alertas.log y en el journal."
  return 0
}
