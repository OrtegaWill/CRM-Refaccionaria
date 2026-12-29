# IT-nnnn: los demás textos de pantalla en tú pasan a usted (número lo asigna el coordinador)

- **Estado:** Escrita (2026-12-29, duet, a pedido del coordinador en 0b1799d), sin lanzar. **Tipo:** simple (solo textos; DEC-104). **Programa sugerido:** `duet`. **Modelo:** Haiku para el cambio; Sonnet para el barrido. **Revisor:** ninguno (simple). **Rama:** `iter/IT-nnnn-textos-en-usted`, base `main`; PR en borrador. **Prioridad:** baja. **Va después de** la ficha «textos de la autorización de otra persona en usted» (no comparten archivos salvo `administracion.errores.ts`, en líneas distintas).
- **Hueco:** la regla de textos de Ortega pide usted formal, y quedan textos de pantalla en tú.

## Objetivo
Que ningún texto que vea el usuario hable de tú, sin cambiar comportamiento.

## Alcance
- **Sí:**
  1. **Barrido** de cadenas visibles (plantillas, `*.mensajes.ts`, `*.errores.ts`, constantes `MENSAJE_*`/`AVISO_*`) en `aplicacion/src/app/**` y `bibliotecas/nucleo/**`, buscando formas de tú (imperativos y segunda persona: «vuelve», «revisa», «inténtalo», «haz», «elige», «escribe», «puedes», «tienes», «tu », «-te» enclíticos…). Lista en la ficha, con `archivo:línea` y el texto nuevo, antes de cambiar nada; el coordinador la aprueba.
  2. Los ya vistos: `credito/abono-formulario.ts:269` («Resuélvelo allá o vuelve a intentarlo»), `credito/estado-cuenta.ts:142` y `credito/estado-cuenta-proveedor.ts:153` («vuelve a intentarlo»), `ventas/cobro.ts:101` («vuelve a intentarlo»), `bibliotecas/nucleo/administracion/administracion.errores.ts:56` («Revisa los datos e inténtalo de nuevo») y `:101` («Haz el corte… y vuelve a intentarlo»).
  3. Las pruebas que citan esas cadenas, con el texto nuevo literal.
- **No:** comentarios de código; textos del servidor (otra ficha si hace falta); la autorización de otra persona (su propia ficha); cambiar claves, `data-*` o comportamiento.

## Criterios (pasa / falla)
- AC-1: la lista del barrido está en la ficha y cada renglón quedó en usted.
- AC-2: `ng test aplicacion` (completo en la CI; filtrado a los archivos tocados en local) y `semaforo-local.sh frontend` en verde.
- AC-3: los recorridos que comparan textos (buscar en `herramientas/recorrido/` cada cadena cambiada) se ajustan solo si citan la cadena; si alguno la cita, se amplía la reserva antes.
- Mutación: devolver uno de los textos a tú hace fallar su prueba.

## Archivos reservados
Los que liste el barrido (se aprueban con la lista); de entrada, los seis de 2 y sus `.spec.ts`. Esta ficha.

## Dependencias
Después de la ficha de la autorización. **Datos del negocio:** ninguno.

## Reporte del programador

## Reporte del revisor
