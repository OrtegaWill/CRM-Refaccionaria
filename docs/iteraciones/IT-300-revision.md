# IT-300 — Revisión (DEC-170, riesgo de pérdida de datos; ciclo 1 de 2)

**Veredicto: PASA en Linux. Windows (.ps1): sin defectos por lectura, NO VERIFICADO en ejecución; no se fusiona sin la CI de Windows en verde.** Revisado `adea194d` contra `origin/main`.

- **Reserva: PASA.** Solo `refaccionarias-platform/instalador/` y la ficha.
- **H1 PASA.** `linux/lib/comun.sh:61-67` vuelca a `.parcial`, `sync` y renombra; `conservar_previos` (`:306`) quita parciales. Windows `windows/lib/comun.ps1:183-199` con `Flush($true)` y `Move-Item`; `windows/instalar.ps1:688` atrapa la excepción y devuelve `$null`, así el servicio se vuelve a arrancar.
- **H2 PASA.** `linux/instalar.sh:688-697` deshabilita, detiene y conserva la marca; si no puede, lo dice. Windows `windows/instalar.ps1:738-745` hace lo mismo con inicio manual. Respeta DEC-214: no hay mezcla y la recaptura es a mano.
- **H3 PASA.** `linux/respaldo.sh:77` y `windows/respaldo.ps1:92-94`, después del candado: falla, informa y no escribe ni borra.
- **H4 (solo Windows), por lectura.** `windows/instalar.ps1:588-596` aplica la cuenta y la recuperación en cada corrida, y `:564-575` aplica la lista de acceso siempre. Corre antes de la salida por misma versión (`:926`). La prueba está en `probar-windows.ps1:390-399`.
- **LEEME, Recuperación:** describe el comportamiento nuevo (H2, H3 y parciales).
- **Pruebas:** `probar-hallazgos-linux.sh` pasa 5 de 5. `bash -n` correcto en todos los `.sh`. No hay `shellcheck` en el servidor.
- **Mutaciones (3, todas mueren limpias):** M1, volcar sin `.parcial`, muere en «H1: un volcado cortado quedó con nombre de respaldo previo». M2, sin `systemctl disable`, muere en «H2: el servicio quedó con arranque automático». M3, sin revisar la marca en `respaldo.sh`, muere en «H3: con la marca el respaldo debía fallar».
- **Menores (no bloquean):** (a) `sync ARCHIVO` exige coreutils 8.24 o posterior; con uno más viejo, toda actualización se detiene sin respaldo, pero sin pérdida de datos. (b) Lo pendiente que declara el programador: el respaldo instalado sigue siendo el anterior, sin H3, hasta que una actualización termina bien. Lo decide el coordinador.
- **No verificado:** la ejecución de los `.ps1` (`probar-hallazgos-windows.ps1`, H4 y la prueba de H3 en Windows) y las pruebas de punta a punta de Linux (instalación real). La rama no está subida y no tiene PR, así que no hay CI que citar.
- Secretos y datos reales: ninguno.
- Limpieza: sin procesos ni contenedores propios; la copia temporal se borró.
