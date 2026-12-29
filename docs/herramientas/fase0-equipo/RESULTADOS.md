# Resultados de la fase 0

Cómo llenar:
- **Equipo**: un nombre corto inventado (PC1, PC2, iPhone1, Android1, Mac1, Servidor-W, Servidor-L).
  No escribir nombres de la empresa, direcciones IP reales ni nombres de personas: el repositorio es público.
- **Real o virtual**: `Real` o `Virtual`. Si es `Virtual`, el resultado se escribe **Orientativa**.
- **Resultado**: `Pasa`, `Falla` u `Orientativa`.
- **Huella**: solo los primeros 8 caracteres.
- Agrega las filas que hagan falta (una por equipo y navegador).

## Equipos usados

| Equipo | Real o virtual | Sistema y versión | Navegadores y versión | TPM / Secure Enclave | En dominio / MDM | Fecha |
|---|---|---|---|---|---|---|
| PC1 | | | | | | |
| PC2 | | | | | | |
| iPhone1 | | | Safari | No aplica | No aplica | |
| Android1 | | | Chrome | No aplica | No aplica | |
| Mac1 | | | | | | |
| Servidor-W | | | No aplica | No aplica | | |
| Servidor-L | | | No aplica | No aplica | | |

## Pruebas

| Prueba | Equipo | Real o virtual | Navegador | Resultado | Huella | Notas |
|---|---|---|---|---|---|---|
| 1. Cuenta sin administrador, Edge | | | Edge | | | |
| 1. Cuenta sin administrador, Chrome | | | Chrome | | | |
| 1. Revocar corta la petición siguiente | | | | | | |
| 2. Llave en TPM | | | | | | |
| 2. Llave sin TPM (software) | | | | | | |
| 3. Sin dominio, Edge elige solo | | | Edge | | | Cada cuánto pregunta: |
| 3. Sin dominio, Chrome elige solo | | | Chrome | | | Cada cuánto pregunta: |
| 4. Permiso aprobado con otra cuenta | | | | | | |
| 4. En la otra cuenta: sin certificado | | | | | | |
| 5. Cambio de contraseña, TPM | | | | | | |
| 5. Cambio de contraseña, software | | | | | | |
| 5. Restablecer contraseña, TPM | | | | | | |
| 5. Restablecer contraseña, software | | | | | | |
| 6. Borrar datos y reiniciar | | | | | | |
| 6. Ventana privada | | | | | | |
| 6. Por IP | | | | | | |
| 6. Por nombre | | | | | | |
| 7. iPhone: confianza y perfil | | | Safari | | | Versión de iOS: |
| 7. iPhone: borrar datos | | | Safari | | | |
| 7. iPhone: reiniciar | | | Safari | | | |
| 7. iPhone: a los 8 días | | | Safari | | | Fecha: |
| 8. Android: confianza y .p12 | | | Chrome | | | Avisos al entrar: |
| 8. Android: borrar datos | | | Chrome | | | |
| 8. Android: reiniciar | | | Chrome | | | Avisos tras reiniciar: |
| 8. Android: a los 8 días | | | Chrome | | | Fecha: |
| 9. iPhone: quitar bloqueo de pantalla | | | Safari | | | Aviso exacto: |
| 9. Android: quitar bloqueo de pantalla | | | Chrome | | | Aviso exacto: |
| 10. Servidor en Windows, cliente autofirmado 9999 | | | | | | TLS: |
| 10. Servidor en Linux, cliente autofirmado 9999 | | | | | | TLS: |
| 10. Modo autofirmado (opcional) | | | | | | Quién lo aceptó: |
| 11. Autoridad 9999 aceptada, Windows | | | | | | |
| 11. Autoridad 9999 aceptada, iPhone | | | Safari | | | |
| 11. Autoridad 9999 aceptada, Android | | | Chrome | | | |
| 11. Sigue tras renovar, Windows | | | | | | Serie antes/después: |
| 11. Sigue tras renovar, iPhone | | | Safari | | | |
| 11. Sigue tras renovar, Android | | | Chrome | | | |
| Extra. Sin certificado ni política, Edge | | | Edge | | | ¿Ventana? |
| Extra. Sin certificado ni política, Chrome | | | Chrome | | | ¿Ventana? |
| Extra. Con certificado ajeno, Edge | | | Edge | | | ¿Ventana? ¿Cancelar? |
| Extra. Con certificado ajeno, Chrome | | | Chrome | | | ¿Ventana? ¿Cancelar? |
| Extra. Con certificado ajeno y política, Edge | | | Edge | | | |
| Extra. Con certificado ajeno y política, Chrome | | | Chrome | | | |

## Mac (DEC-316)

| Prueba | Equipo | Real o virtual | Navegador | Resultado | Huella | Notas |
|---|---|---|---|---|---|---|
| M1. Secure Enclave, Safari | | | Safari | | | Protección: |
| M1. Secure Enclave, Chrome | | | Chrome | | | |
| M1. Software (si se usó), Safari | | | Safari | | | |
| M1. Software (si se usó), Chrome | | | Chrome | | | |
| M2. Cuenta estándar | | | | | | |
| M2. Cuenta administradora | | | | | | |
| M3. Política de Chrome sin perfil | | | Chrome | | | Estado en chrome://policy: |
| M4. Preferencia de identidad, Safari | | | Safari | | | ¿Orden o a mano? |
| M4. Preferencia de identidad, Chrome | | | Chrome | | | |
| M5. Avisos del llavero, Safari | | | Safari | | | Cuántas veces: |
| M5. Avisos del llavero, Chrome | | | Chrome | | | Cuántas veces: |
| M6. Cambio de contraseña | | | | | | |
| M6. Restablecer contraseña | | | | | | |
| M7. Borrar datos y reiniciar | | | | | | |
| M8. Otra cuenta: sin certificado | | | | | | |
| M9. Método anterior, Safari | | | Safari | | | ¿Ventana? |
| M9. Método anterior, Chrome | | | Chrome | | | ¿Ventana? |
| M9. Con certificado ajeno | | | | | | ¿Ventana? ¿Cancelar? |

## Lo que comprobó el agente (no sustituye las pruebas de arriba)

| Qué | Dónde | Resultado |
|---|---|---|
| Huella recibida igual a la calculada con openssl | Mac, curl, servidor en loopback | Pasa |
| Sin certificado responde "sin certificado"; un encabezado falso se ignora | Mac, curl | Pasa |
| Huella revocada: 403 en la petición siguiente, misma conexión | Mac, curl (conexión reutilizada) | Pasa |
| Certificado del servidor cambiado sin reiniciar (renovar) | Mac, openssl s_client | Pasa |
| Archivo de certificado dañado: sigue el anterior y avisa | Mac | Pasa |
| Autoridad 9999 con límite de nombres validada por openssl | Mac, openssl | Pasa |
| .p12 del teléfono: 3DES, una sola descarga, contraseña de 16 | Mac, openssl | Pasa |
| Mac: llave en Secure Enclave no exportable | Mac (macOS 27, M2), sc_auth | Pasa |
| Mac: llave software con `security import -x` | Mac (macOS 27) | Falla: se pudo exportar |
| Mac: preferencia de identidad por orden | Mac, llavero temporal | No verificada (error 36) |


## PRUEBAS REALIZADAS
### Prueba 1 — 2026-12-24 — PASA (con hallazgo TPM)
- Equipo: PC1 (portátil física), Windows 11 Enterprise compilación 26300, en un dominio corporativo (dato omitido) (la prueba 3 sin dominio queda pendiente en otra PC).
- Cuenta de dominio sin administrador. preparar.ps1 aprobado con otra cuenta administradora, código 0; huella de confianza coincidente.
- Políticas AutoSelectCertificateForUrls: Edge estado Aceptar y Chrome estado Válido, nivel obligatorio, patrones con el nombre corto del equipo, su nombre local, la IP del adaptador y localhost, puerto 8443, filtro O=Plataforma-Equipos.
- Certificado creado sin administrador: CN=Equipo-B24367, O=Plataforma-Equipos, primeros 8 EDECCD5C, vence 9999-12-30, protección software (Microsoft Software Key Storage Provider).
- HALLAZGO: el intento por defecto en TPM falló: CertEnroll::CX509Enrollment::_CreateRequest: Tipo de proveedor no definido. 0x80090017 (NTE_PROV_TYPE_NOT_DEF). El guion cayó a software.
- Certificado preexistente en la cuenta: CN=localhost autofirmado, huella omitida; no interfirió.
- Edge 159.0.4402.70: CERTIFICADO RECIBIDO EDECCD5C, TLS 1.3, sin ventana de selección. Revocar 200, petición siguiente 403 misma conexión, PASA: se cortó. Reactivar: lista de revocadas vacía.
- Chrome 158.0.8127.109: CERTIFICADO RECIBIDO EDECCD5C, TLS 1.3, sin ventana de selección. Revocar 200, petición siguiente 403 misma conexión, PASA: se cortó. Reactivar: lista de revocadas vacía.

### Prueba 10 — mitad Windows observada el 2026-12-24 — PASA en Windows, Linux pendiente
- Servidor en Windows 11 Enterprise compilación 26300, modo autoridad, aceptó el certificado de equipo autofirmado con vencimiento 9999-12-30 en Edge y Chrome, TLS 1.3.
- Falta repetir con servidor en Linux y repreparar la PC contra ese servidor.

### Prueba 2 — 2026-12-24 — TPM FALLA en esta PC, software PASA
- TPM presente 2.0, STMicroelectronics ST33TPHF2XSPI, según estado.ps1.
- crear-certificado-equipo.ps1 -Proteccion TPM: No se pudo crear la llave en el TPM: CertEnroll::CX509Enrollment::_CreateRequest: Tipo de proveedor no definido. 0x80090017 (-2146893801 NTE_PROV_TYPE_NOT_DEF). ERROR: Se pidió solo TPM.
- No se creó certificado TPM. La mitad software quedó cubierta por la prueba 1 con el certificado EDECCD5C, Microsoft Software Key Storage Provider, CERTIFICADO RECIBIDO en Edge y Chrome.

### Prueba 6 — 2026-12-24 — PASA sin reinicio, reinicio pendiente
- Tras borrar historial, cookies y caché desde siempre en Edge y Chrome:
  Edge nombre normal, IP normal, nombre InPrivate e IP InPrivate: CERTIFICADO RECIBIDO EDECCD5C en las 4.
  Chrome nombre normal, IP normal, nombre incógnito e IP incógnito: CERTIFICADO RECIBIDO EDECCD5C en las 4.
- Dirección IP usada: la del adaptador virtual WSL (omitida), misma PC servidor y cliente; nombre del equipo omitido. Sin avisos de seguridad ni ventana de selección reportados.
- Pendiente: reiniciar la PC, rearrancar el servidor y repetir; la IP virtual puede cambiar tras el reinicio.

### Prueba extra IT-842 — 2026-12-24 — Edge interrumpe con certificado ajeno, Chrome no
- PC en dominio, cuenta sin administrador. Certificado preexistente CN=localhost (huella omitida) presente en todos los pasos; nunca se ofreció.
- Paso 2, solo confianza, sin certificado de equipo y sin política: Edge SIN CERTIFICADO sin ventana; Chrome SIN CERTIFICADO sin ventana. Nota: Chrome conservó en memoria el certificado borrado hasta cerrarlo por completo; al reabrir salió SIN CERTIFICADO. Verificar procesos del navegador, no solo cerrar ventanas.
- Certificado ajeno creado: CN=Otro-5A62EF, O=Prueba-Ajena, primeros 8 E7C72E05, software.
- Paso 4, ajeno instalado, sin política: Edge mostró ventana "Selecciona un certificado para la autenticación" ofreciendo Otro-5A62EF (emisor fase0-equipo); al Cancelar cargó SIN CERTIFICADO. Chrome no mostró ventana y entró directo a SIN CERTIFICADO.
- Paso 5, ajeno instalado, con política AutoSelectCertificateForUrls filtro O=Plataforma-Equipos: Edge volvió a mostrar la ventana ofreciendo el ajeno; al Cancelar cargó SIN CERTIFICADO. Chrome entró directo a SIN CERTIFICADO sin ventana.
- Conclusión: la política no suprime la ventana en Edge cuando ningún certificado cumple el filtro. Una PC del método anterior con un certificado de otra organización emitido por la misma autoridad sería interrumpida en Edge en cada entrada, aunque Cancelar la deja pasar sin certificado. En Chrome no hay interrupción.
- 
### Prueba 11 — parte Windows, 2026-12-24 — PASA en Windows, teléfonos pendientes
- Autoridad local sin vencimiento (vence 9999-12-31) aceptada en Windows al instalar la confianza; huella 7ED3452B.
- Certificado de equipo nuevo CN=Equipo-4A706B, primeros 8 F271F467, software, conviviendo con el ajeno E7C72E05: Edge y Chrome CERTIFICADO RECIBIDO sin ventana. Nota: Chrome no vio el certificado nuevo hasta terminar sus procesos en segundo plano y reabrir.
- Serie del certificado del servidor antes: 75FEEEB3200381667A22EF769D6A5411, vence 2028-12-23.
- servidor-admin.ps1 renovar sin cerrar el servidor: resultado renovado, serie nueva 5E07A765850269B78B6E57321ADF885B, mismo vencimiento.
- Tras cerrar y abrir Edge y Chrome por completo: CERTIFICADO RECIBIDO F271F467 en los dos, serie nueva visible, sin avisos de seguridad ni ventana de selección.
- Pendiente: repetir en iPhone y Android con la confianza ya instalada en esos equipos.


### M0/M1 — Mac, 2026-12-26 — PASA en cuenta administradora
- MacBook Air M2 (Mac14,2), macOS 27.3.1 (26C91), usuario won administrador, Secure Enclave sí, sin MDM. Servidor en la misma Mac, modo autoridad, dirección localhost.
- Estado inicial limpio: sin identidades, sin confianza, sin política de Chrome. Safari 27.3.1, Chrome 159.0.8154.113.
- Confianza instalada en llavero del sistema, huella 7E4A0E57, verificada por estado.
- Certificado creado (se): CN=Equipo-D2DC7C, O=Plataforma-Equipos, primeros 8 B6514BAC, vence 9999-12-31.
- Safari https://localhost:8443/: CERTIFICADO RECIBIDO B6514BAC, TLS 1.2, serie del servidor 7531E5C2943E967E375526BAA008D6F3 vence 2028-12-25.
- Chrome: ventana de selección ofreciendo Equipo-D2DC7C; al aceptar, CERTIFICADO RECIBIDO B6514BAC, TLS 1.2.

### M3/M4/M5/M7 — Mac, 2026-12-26 — PASA con aviso único de Safari tras reiniciar
- M3: politica-chrome para https://localhost:8443 escrita en preferencias de usuario; chrome://policy AutoSelectCertificateForUrls fuente Plataforma, usuario actual, nivel Recomendado, estado Válido; página CERTIFICADO RECIBIDO.
- M4: preferencia de identidad guardada para https://localhost:8443/ por el guion; Safari y Chrome CERTIFICADO RECIBIDO sin anuncios.
- M5 sin reinicio: Safari 3/3 y Chrome 3/3 recibido, 0 avisos cerrando con Cmd+Q entre entradas.
- M7 acotado a localhost: no aparecieron datos de localhost en Safari ni Chrome. Tras reiniciar la Mac y rearrancar el servidor con la misma autoridad, Chrome recibido sin anuncios; Safari mostró diálogo de selección Equipo-D2DC7C una vez pese a la preferencia, al Continuar recibido, y al repetir tras Cmd+Q entró directo sin diálogo.


### M9 extra — Mac, 2026-12-26 — cerrada con hallazgo
- limpiar borró identidad Secure Enclave, preferencia y confianza, pero dejó la política de Chrome instalada; se quitó a mano con defaults delete com.google.Chrome AutoSelectCertificateForUrls.
- Solo confianza 7E4A0E57, sin identidad ni política: Safari y Chrome SIN CERTIFICADO sin diálogo.
- Certificado ajeno (se) CN=Otro-706738, O=Prueba-Ajena, primeros 8 9B48FB1F, sin política ni preferencia: Safari y Chrome interrumpieron con diálogo ofreciendo Otro-706738; al Cancelar, SIN CERTIFICADO. A diferencia de Chrome en Windows, que no interrumpió.
- Con política de Chrome puesta: volvió a aparecer Otro-706738; al Cancelar, SIN CERTIFICADO. La política no suprime la ventana en Chrome de Mac si ningún certificado cumple el filtro.

### Prueba 7 día 0 y 11 parte iPhone — 2026-12-26 — PASA, repetición día 8 el 2027-01-03
- iPhone iOS 27.3.1, mismo wifi de casa, con bloqueo. Servidor en la Mac por 192.168.1.119, autoridad huella 7E4A0E57.
- Confianza Fase0 instalada por perfil y activada plenamente en Ajustes de confianza de certificados.
- Perfil Movil-ios-94A08B instalado, primeros 8 13F8AA46. Safari https://192.168.1.119:8443/: CERTIFICADO RECIBIDO.
- Revocar: estado 200, petición siguiente 403 misma conexión, PASA se cortó. Reactivar en la Mac: lista de revocadas vacía; Safari recibido sin pedir seleccionar certificado.
- Borrado acotado: no apareció 192.168.1.119 en datos de Safari. Tras reiniciar el iPhone: CERTIFICADO RECIBIDO sin pedir certificado ni Face ID.
- Prueba 11 iPhone: renovar cambió serie del servidor de 7531E5C2943E967E375526BAA008D6F3 a 0E8C3FEC2EEB767E5A342D418A25176A, vence 2028-12-25; tras cerrar Safari correctamente, CERTIFICADO RECIBIDO.
- Pendiente: repetición día 8 el 2027-01-03 sin reinstalar perfiles, y prueba 9 quitar bloqueo después de esa repetición.

### Pruebas de Android (8, 9 Android y 11 Android) — 2026-12-26 — DADAS POR BUENAS por decisión de Ortega, NO ejecutadas
- Ortega no tiene un equipo Android para probar. Para no retrasar la autorización por equipo físico, las acepta como buenas (DEC-322). No hay datos medidos: la fila queda como «Aceptada sin ejecutar», no como «Pasa».
- Riesgo asumido: el comportamiento de Chrome en Android con el .p12 (avisos al entrar, tras reiniciar, a los 8 días, y al quitar el bloqueo de pantalla) no está verificado. Se confirmará con el primer Android real de un cliente; si falla, se registra y se corrige entonces.
- Lo que sí cubre el equivalente de iPhone y las pruebas del agente: .p12 con 3DES, una sola descarga y contraseña de 16 (openssl), y la huella revocada que corta la petición siguiente.

### Revisión del archivo — 2026-12-26 (coordinador)
- Pasa: 1 (PC1 Edge y Chrome), 10 (Windows), 11 (Windows e iPhone), 7 día 0 (iPhone), 6 sin reinicio, M0/M1, M3, M4, M5, M7 acotado y M9 (Mac).
- Hallazgos que afectan el diseño: (a) 2: el TPM falla en PC1 (0x80090017), el guion cae a software; (b) extra: un certificado ajeno hace que Edge (Windows) y Safari y Chrome (Mac) muestren la ventana de selección; Cancelar deja SIN CERTIFICADO; (c) M1: la llave software de Mac con `security import -x` se pudo exportar, la del Secure Enclave no; (d) Chrome conserva el certificado en memoria hasta terminar sus procesos en segundo plano.
- Pendientes reales: 3 (sin dominio), 4 (otra cuenta), 5 (cambio y restablecer contraseña), 6 con reinicio, 10 con servidor en Linux, 7 y 11 en iPhone a los 8 días (2027-01-03) y 9 iPhone después de esa repetición; Mac M2 (cuenta estándar), M6 y M8, diferidas por Ortega. Ninguna bloquea la fase 1 de la autorización por equipo salvo lo que Ortega decida sobre 3, 4 y 5.

## OpenCode IT-880
Windows 11 físico, dominio, sin administrador, PowerShell 5.1 (sin `pwsh`), almacén `Cert:\CurrentUser\My`. Resultado completo y comandos en `docs/iteraciones/IT-880.md`. Resumen: `probar-autorizar-equipo-windows.ps1` pasa; la autorización contra un servidor local de prueba sale 0 con TLS 1.3 y el certificado nunca llegó nulo en 65 conexiones nuevas; la renovación funciona con el archivo abierto con `FileShare ReadWrite,Delete` y falla sin tocar nada si no se comparte `Delete`. Sin probar: administrador (UAC, HKLM, `confiar-pc`, tarea SYSTEM), TPM, política de dominio y PowerShell 7.
