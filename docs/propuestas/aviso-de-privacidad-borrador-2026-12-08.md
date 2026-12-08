# BORRADOR de aviso de privacidad integral (versión 0.1, 2026-12-08)

> **NO ES ASESORÍA LEGAL; requiere revisión de un abogado.** Borrador aprobado por Ortega (DEC-252) solo para revisión legal. Repositorio público: sin datos reales ni nombre del cliente (DEC-126, DEC-128). Marcadores: `[VERIFICAR CON ABOGADO]` (jurídico), `[VERIFICAR CON EL CLIENTE]` (hecho operativo), `[POR COMPLETAR POR EL CLIENTE]` (dato en blanco). Rutas relativas a `refaccionarias-platform/docs/` (EXP/).

## 0. Qué datos trata hoy el sistema (verificado en el expediente)

| Dato | Finalidad en el expediente | Fuente |
|---|---|---|
| Nombre o razón social, tipo de persona, identificador fiscal (RFC) de clientes y proveedores | Relación comercial y fiscal | `05-data-model/diccionario-datos.md` §2 y §18 |
| Contactos: nombre, puesto, teléfono, teléfono alterno, correo, preferencia de contacto, bandera de consentimiento para comunicaciones | Relación comercial | mismo, `ter_contacto` (~l. 905-925) |
| Direcciones (calle, colonia, municipio, estado, código postal, referencias) | Relación comercial y fiscal | mismo, tablas de direcciones TER (~l. 930-945) |
| Placa, número de serie e identificador de unidades (vehículos) | Relación comercial; taller | mismo, §3 y §18; `08-specifications/clientes/SPEC-TER-001-terceros-unidades.md` |
| Datos fiscales del receptor para el CFDI | Obligación fiscal | mismo §18; `08-specifications/administracion/SPEC-FIS-001-facturacion.md` |
| Taller (segunda entrega): nombre del cliente, de quien acepta, autoriza y recibe; firmas y evidencia de autorización; fotografías de la unidad y del trabajo; pertenencias y daños; texto libre; personal que atiende, con tiempos | Evidencia y control del servicio; auditoría | `05-data-model/diccionario-datos.md` §18; `08-specifications/taller/SPEC-TAL-001-recepcion-orden.md` |
| CRM: texto de interacciones y tareas (con quién, quién registró, cuándo). No guarda teléfono, correo ni dirección propios, grabaciones ni archivos | Seguimiento comercial | `08-specifications/crm/SPEC-CRM-001-seguimiento.md` §8 |
| Usuarios del sistema: nombre, nombre de acceso, resumen (hash) de contraseña, intentos fallidos, sesiones | Operación y auditoría | `05-data-model/diccionario-datos.md` §17c |
| Bitácora: quién, qué campo cambió (valor anterior y nuevo), cuándo, dispositivo; nunca el texto de CRM ni contraseñas; no se puede borrar | Auditoría (BR-CORE-003) | mismo §12; `08-specifications/crm/SPEC-CRM-001-seguimiento.md` §8 |
| Dispositivos autorizados de la sucursal | Seguridad de acceso | `08-specifications/administracion/SPEC-SYN-001-dispositivos.md` |
| Ventas y cobros: no se guardan datos de tarjeta, solo la referencia de aprobación de la terminal | Operación | `05-data-model/diccionario-datos.md` §18 |

Hechos de tratamiento verificados:
- Respaldos: 14 diarios, cifrados (NFR-RES-06, NFR-PRO-03; `02-requirements/requisitos-no-funcionales.md`).
- Seguridad: TLS en tránsito; base con acceso restringido por permiso (`04-architecture/arquitectura-seguridad.md` l. 52).
- Datos en la sucursal (on-premise); réplica al servicio central de la misma empresa (`08-specifications/crm/SPEC-CRM-001-seguimiento.md` §8). La mensajería (WhatsApp) no existe aún (`04-architecture/integraciones.md`).
- Sin borrado automático en E1: el borrado se atiende a mano con soporte (SPEC-CRM-001, N8).
- Tecnologías de rastreo: en lo revisado no hay cookies de terceros ni analítica; la aplicación no guarda borradores en el navegador y no conserva respuestas de `/crm` en el trabajador de servicio (SPEC-CRM-001 §8). Búsqueda de «cookie/analytics/telemetría» en `04-architecture/` y `docs/` sin resultados. `[VERIFICAR CON EL CLIENTE]` (revisión del frontend final antes de publicar).

### Qué falta decidir
1. Identidad, domicilio y contacto del responsable, y persona o área de datos personales (`[POR COMPLETAR POR EL CLIENTE]`).
2. Plazos de conservación y procedimiento de borrado (SPEC-CRM-001 N8; hoy sin plazo) `[VERIFICAR CON ABOGADO]`. Interacción con la conservación fiscal.
3. Mecanismo de consentimiento y de negativa para finalidades secundarias; hoy solo existe la bandera `consentimiento_comunicaciones` y NFR-PRO-02 es V1, PROPUESTO.
4. Si el negocio hará mercadotecnia o campañas (no se pide: G-CRM-12). Si no, se eliminan las finalidades secundarias.
5. Datos sensibles: el sistema no los pide (la pantalla de CRM advierte no anotar salud ni tarjetas, pero no revisa el texto libre). Confirmar que no se tratan `[VERIFICAR CON ABOGADO]`.
6. Proveedor de timbrado y PAC: no elegidos (CE-14, SPEC-FIS-002); su nombre debe ir en transferencias al elegirse.
7. Medio de recepción de solicitudes ARCO y quién las atiende.

## 1. Identidad y domicilio del responsable
- Responsable: `[POR COMPLETAR POR EL CLIENTE]` (nombre o razón social).
- Domicilio: `[POR COMPLETAR POR EL CLIENTE]`.
- Contacto de privacidad (correo, teléfono, área o persona): `[POR COMPLETAR POR EL CLIENTE]`.
- La obligación de identificar al responsable y su domicilio la exige la ley `[VERIFICAR CON ABOGADO]`.

## 2. Datos personales que recabamos
Directamente de usted en mostrador, taller o por teléfono `[VERIFICAR CON EL CLIENTE]`: nombre o razón social, RFC, domicilio, teléfono, correo, datos de contacto y de su vehículo (placa, número de serie), datos fiscales para facturar, y, en servicio de taller, firmas, fotografías de la unidad y datos de quien recibe o autoriza. Sobre su historial: compras, cotizaciones, cobros y crédito (en las especificaciones de finanzas), y notas de seguimiento comercial. No recabamos datos de tarjetas (solo referencia de aprobación de la terminal). No se solicitan datos personales sensibles `[VERIFICAR CON ABOGADO]`.
Aviso sobre menores o personas físicas con actividad empresarial: `[VERIFICAR CON ABOGADO]`.

## 3. Finalidades
**Primarias (necesarias para la relación):**
- Identificarle, cotizar, vender, cobrar, entregar y dar garantía o devolución.
- Facturar y cumplir obligaciones fiscales (CFDI).
- Administrar crédito, cuentas por cobrar y cobranza, cuando aplique `[VERIFICAR CON EL CLIENTE]`.
- Registrar y dar servicio de taller y sus autorizaciones.
- Seguimiento posventa y atención de consultas (CRM).
- Seguridad, auditoría y control interno del sistema (usuarios y bitácora).

**Secundarias (no necesarias; solo si el negocio las adopta):** enviar promociones o comunicaciones comerciales y encuestas. `[VERIFICAR CON EL CLIENTE]` si se usarán; hoy el sistema no envía mensajes (SPEC-CRM-001 §8).
**Mecanismo de negativa:** `[POR COMPLETAR POR EL CLIENTE]` (por ejemplo, casilla en la ficha del cliente, que corresponde a `consentimiento_comunicaciones`, o aviso por correo a la dirección de la sección 1). La negativa no afecta la relación comercial `[VERIFICAR CON ABOGADO]`. Debe poder manifestarse al recabar el dato o después `[VERIFICAR CON ABOGADO]`.

## 4. Transferencias y remisiones
- **Proveedor de timbrado y PAC:** al emitir un CFDI, los datos fiscales del receptor se envían al proveedor y al PAC para timbrar. Nombre: `[POR COMPLETAR POR EL CLIENTE]` (no elegido). Se solicita que el aviso lo cubra (SPEC-FIS-002 §seguridad, CE-14). `[VERIFICAR CON ABOGADO]` si requiere consentimiento o es transferencia exenta por obligación legal, o remisión a un encargado.
- **Autoridades fiscales (SAT):** por obligación legal `[VERIFICAR CON ABOGADO]`.
- **Servicio central de la misma empresa:** réplica de datos entre sucursal y central; no es un tercero distinto `[VERIFICAR CON ABOGADO]`.
- Otros destinatarios (contador, mensajería, nube): no hay en el expediente; `[VERIFICAR CON EL CLIENTE]`. No se venden ni ceden datos a otros fines.

## 5. Derechos ARCO
Usted puede acceder, rectificar, cancelar u oponerse al tratamiento de sus datos `[VERIFICAR CON ABOGADO]`. Solicitud a: `[POR COMPLETAR POR EL CLIENTE]` (medio, domicilio, horario). Debe incluir: nombre y medio para respuesta, documento que acredite identidad o representación, descripción clara de los datos y del derecho, y los datos que ayuden a localizarlos. Plazos de respuesta y de ejecución: `[VERIFICAR CON ABOGADO]`. La cancelación puede estar limitada por obligaciones fiscales y de conservación (bitácora y documentos fiscales no se borran) `[VERIFICAR CON ABOGADO]`. Hoy el borrado se atiende de forma manual con soporte `[VERIFICAR CON EL CLIENTE]`.
Conservación: `[POR COMPLETAR POR EL CLIENTE]` (plazo pendiente, ver §0).

## 6. Revocación del consentimiento y limitación de uso
Puede revocar su consentimiento o pedir limitar el uso o divulgación de sus datos en el mismo medio de la sección 5 `[VERIFICAR CON ABOGADO]`. Para comunicaciones comerciales puede retirar la autorización cuando quiera; el sistema la registra por contacto (`consentimiento_comunicaciones`, `consentimiento_en`). Registro de listas de exclusión: `[VERIFICAR CON ABOGADO]`.

## 7. Tecnologías de rastreo
La aplicación no usa cookies de terceros ni herramientas de analítica en lo revisado del expediente `[VERIFICAR CON EL CLIENTE]`. Usa sesiones propias con tokens, almacenadas como resumen en el servidor, para mantener su acceso (usuarios del sistema, no clientes). Sin portal público de clientes ni tienda en línea (fuera de alcance). Si cambia, se actualizará este aviso.

## 8. Medios para limitar el uso, y seguridad
Medidas: acceso por permisos, bitácora, cifrado en tránsito y de respaldos, contraseñas como hash. Sin garantía de seguridad absoluta `[VERIFICAR CON ABOGADO]`.

## 9. Cambios al aviso y autoridad
Los cambios se publicarán en: `[POR COMPLETAR POR EL CLIENTE]` (mostrador, sitio, correo). Derecho de acudir a la autoridad de protección de datos personales competente `[VERIFICAR CON ABOGADO]` (nombre vigente de la autoridad).

## 10. Versión y fecha
Versión 0.1, borrador del 2026-12-08. Última actualización del aviso: `[POR COMPLETAR POR EL CLIENTE]`. Revisión de abogado: `[POR COMPLETAR]`.
Modalidades (integral, simplificado, corto) y su ubicación en cada punto de recolección: `[VERIFICAR CON ABOGADO]`.
