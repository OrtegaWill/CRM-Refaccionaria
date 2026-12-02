---
name: pantalla-frontend
description: Cómo se construye una pantalla de la plataforma ERP + CRM (Angular 22, Design System propio, teclado completo), con las de catálogo y terceros como ejemplo ya revisado. Usar al crear o cambiar pantallas, servicios de API, rutas, banderas o mensajes de error. No usar para comandos de pruebas (ver pruebas-y-ci).
---

# Pantalla del frontend

Ejemplo aprobado para copiar: `aplicacion/src/app/catalogo/` y `terceros/`, con `bibliotecas/nucleo/catalogo/`. Cómo se ve y se opera: `EXP/04-architecture/diseno-interfaz.md`.

## Dónde va cada cosa

| Lugar | Contiene |
|---|---|
| `bibliotecas/nucleo/<módulo>/` | `*.tipos.ts` (contrato), `*.servicio.ts` (una petición por método) y `*.mensajes.ts` (código del servidor → texto) |
| `bibliotecas/ui/` | Componentes del Design System. No se crean variantes en una pantalla |
| `aplicacion/src/app/<módulo>/` | Pantallas y formularios |
| `aplicacion/src/app/ter-cat/` | Rutas, permisos y `comun.ts` (importes, fechas, `soloCambios`): reutiliza antes de escribir otro |

## Contrato con el servidor

- Los campos y los códigos de error se copian del §5.1 de la especificación o de `ErroresX.cs`. **No se suponen.** Si el servidor aún no existe y falta un nombre, pregunta al coordinador.
- `llamarApi` nunca lanza: devuelve `ok` o `error` con su `cuerpo`. Los datos extra del error van al nivel del error, no dentro de `detalle`.
- Al editar, manda **solo lo que cambió** (`soloCambios`) y `version`. Lo vaciado va como `null`; un obligatorio vacío no deja guardar.
- **Lo que el usuario no puede ver no se manda,** ni como `null` (el costo).
- Toda escritura lleva `Idempotency-Key`. El reintento de la misma captura usa la misma clave.
- Empresa y sucursal salen de la sesión, nunca de la pantalla.
- 428: el interceptor abre la autorización y reenvía. La pantalla no lo maneja.
- Simular y aplicar: aplicar envía la `huella` del servidor; cualquier cambio de datos la descarta.

## Rutas, permisos y banderas

- Carga diferida, `canMatch` con la bandera y `guardiaDePermiso`. Sin permiso, la acción no aparece.
- Bandera nueva: en `nucleo/configuracion/entorno.ts` y en los dos `entorno*.ts`, apagada hasta que el servidor esté en main, y protegida como texto en `herramientas/banderas.prueba.mjs`.

## Tamaño

Tabla, selector, búsqueda, segmentado, pestañas y contador se importan de `@ui/pesados`, y solo desde código diferido. El arranque no importa `@ui` ni `@nucleo` completos. Límite del paquete inicial: 500 kB.

## Cantidades, importes y dos personas a la vez (L27)

- Una coma no se acepta ni se borra: «1,5» no es 15. Se pide punto decimal.
- Nunca `+`, `-` ni comparaciones directas con decimales: usa la utilidad decimal común.
- Un 409 no se resuelve reenviando: se vuelve a leer y se recalcula sobre lo nuevo. Si el usuario escribió un valor que otra persona cambió, se le pregunta.
- **Respuesta perdida no es «no se guardó».** El envío queda congelado y se repite igual, con la misma clave, antes de recalcular o editar nada. Solo un 2xx, 409 o 422 lo resuelve.
- Pruebas obligatorias: 0.1 + 0.2, «1,5», A y B guardando a la vez, y una respuesta perdida de algo que sí se guardó.

**Lector (L29):** cada código va en una cola y agrega lo suyo; nada se descarta porque llegó otro. Se prueba con respuestas diferidas y fuera de orden, nunca con un simulador que responde al instante.

## Teclado y accesibilidad

Todo se hace sin ratón: foco visible, orden lógico, Escape cierra, y el foco regresa a donde estaba. Los errores van en su campo y se anuncian. Cada pantalla pasa `violacionesAxe`, con sus paneles abiertos.

## Pruebas mínimas por pantalla

Con las ayudas de `aplicacion/src/pruebas/`: lista, vacío, error y cargando; cuerpo **exacto** de cada petición con literales propios; sin permiso; error del servidor en su lugar; teclado y axe. Datos siempre ficticios.
