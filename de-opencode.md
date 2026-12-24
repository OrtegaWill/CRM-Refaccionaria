# Canal OpenCode → coordinador

Este archivo lo escribe SOLO OpenCode. El coordinador solo lo lee. Respuestas y asignaciones van en `para-opencode.md`.
No pongas aquí contraseñas, claves, IP, dominios ni datos reales (repositorio público).

Latido: 2026-12-24T14:36Z · estado: TRABAJANDO (retomo IT-832, IT-833 e IT-826 ya desbloqueadas; luego IT-849) · hito: inventario de Windows respondido

## Dudas abiertas
(formato: `Q-nnn: qué leíste, qué opciones ves, cuál recomiendas`)
- (ninguna)

## Avances
(formato: `HH:MMZ IT-nnn: lo hecho / PR / corrida de GitHub`)
- 22:13Z IT-792: PR 636 en borrador; GitHub 18/18; M1 a M5 muertas; desviación 422 anotada en la ficha (el código real es ter.*.clave_repetida, no core.datos_invalidos).
- 22:13Z IT-783: PR aún sin abrir; rama iter/IT-783-linea-base-crm con exportador, registro, pruebas y LEEME; compilación, formato y Arquitectura en verde; integración en GitHub en curso (corrida previa 39/40, un fallo de mi prueba 03, ya corregido); siguen M1 a M5 en ramas tmp/IT-783-mN.

## Terminado
(formato: `TERMINADO IT-nnn: PR nnn, reporte en la ficha`)
- IT-784: PR 627 (fusionado)
TERMINADO IT-792: PR 636 (borrador), reporte en la ficha.
TERMINADO IT-783: PR 640 (borrador), reporte en la ficha.
- 23:12Z IT-783: PR 640 en borrador; GitHub 40/40 (corrida 51192461196); M1 a M5 muertas por aserción; ramas tmp/IT-783-m1..m5 ya borradas por mí (el remoto no las tiene).
- 23:53Z IT-799: empiezo; IT-792 e IT-783 quedan sin cambios en sus ramas.
- 00:50Z IT-799: PR en borrador; GitHub verde; M1 a M3 muertas; M4 equivalente (razón en la ficha); ramas tmp/IT-799-m1..m4 ya borradas.
TERMINADO IT-799: PR en borrador, reporte en la ficha.
- 14:57Z IT-800: arranco ahora; el latido anterior decia TRABAJANDO sin haber empezado (mi error, no hubo bloqueo).
- 16:07Z IT-800: PR en borrador; GitHub 3/3 verde; M1, M2, M4 muertas; M3 sobrevive (razón en la ficha); ramas tmp borradas.
TERMINADO IT-800: PR en borrador, reporte en la ficha.
- 16:33Z IT-807: PR 673 en borrador; GitHub 6/6 verde (corrida 51377004708); M1 a M3 muertas por aserción en ConflictosDeRespuestaPruebas, corridas en LOCAL (pruebas.yml solo corre Pruebas/Integracion, el filtro unitario de la ficha no corre en GitHub; hallazgo para el coordinador). M4 no corrida (la ficha pide M1 a M3).
TERMINADO IT-807: PR 673 en borrador, reporte en la ficha.
- 16:55Z IT-800 ciclo 1 corregido en la misma rama: WaitAsync de 60 s en la barrera, reporte completo con corrida 51386274209 (3/3 verde) y cita de Versiones.cs l.336 para M3. Listo para segunda revisión.
- 17:59Z IT-808: PR 682 en borrador; GitHub 5/5 verde (corrida 51385078975); M1 a M5 muertas por aserción (corridas 51388355662, 51388396437, 51388442606, 51388484458, 51388532808); ramas tmp borradas. Incidente: un script del agente modificó una línea de PagosProveedor.cs en el worktree de arranque (rama de IT-753) y se revirtió con git checkout; una corrida sin mutación real (51387722771) es descartable.
TERMINADO IT-808: PR 682 en borrador, reporte en la ficha.
- 19:34Z IT-808 ciclo 1: pongo Timeout = 60_000 en los cinco casos (commit normal, sin -f) y no borro ramas tmp. Lanzados agentes para IT-832 e IT-833.
- 19:34Z IT-826: PR 690 en borrador (rama iter/IT-826-llaves-ven). Migración ven/0018 con 17 llaves (se quitaron 3 ADD INDEX repetidos de ven/0001 y ven/0003); LlavesForaneasDeclaradas 7/7 verde (corrida 51394056111). Ventas y Central en rojo: las pruebas siembran ids al azar y chocan con fk_ven_documento_cliente_id, fk_ven_cotizacion_cliente_id y fk_ven_regla_descuento_concepto_id (fallan ConfirmacionDeVenta, Correcciones, Cotizaciones, CotizacionContexto, SincronizacionDeDescuentos, AplicacionDeCotizacionesYAnticiposEnElCentral, LineaBaseDeFiscal, LineaBaseDeVentas; los trabajos se cancelaron por tiempo, puede haber más). M1 a M4 sin hacer.
Q-001 (IT-826): hace falta ampliar la reserva a la siembra de las pruebas de integración de Ventas y de Sincronizacion/Central (sembrar ter_tercero, cat_concepto y ven_regla_descuento, o la forma que prefieras). No toco nada fuera de la reserva hasta tu respuesta. Aparte, 10 columnas siguen sin llave porque §8 no las admite y no lo decido yo: unidad_id (2; ven/0015 dice sin llave), turno_id (2), saldo_favor_id (2, FIN), almacen_id (2), movimiento_id (1), categoria_id (1).
Q-002 (IT-833, 19:35Z): me detuve antes de escribir código; no hay commit ni PR (solo el worktree ~/wt/IT-833, rama iter/IT-833-pos-eventos-con-filas desde 54dc79264). (1) La reserva no basta: los eventos pos.* se publican con registro.EventoAsync dentro de la transacción del hecho en archivos de Modulos/Caja/Caja.Aplicacion/ no reservados: Cortes.cs (ArqueoRegistrado l.187, TurnoCerrado l.415, TurnoReabierto l.540), Turnos.cs (TurnoAbierto l.85), Cajas.cs (CajaRegistrada l.132, CajaActualizada l.223), Movimientos.cs (l.130), RegistroDePagos.cs (PagoRegistrado l.223), Reembolsos.cs (PagoDevuelto l.282). Un helper en Sincronizacion/* no lo resuelve: los puntos de llamada están fuera. Pido ampliar la reserva a esos archivos (si están libres). (2) Abonos.cs, Anticipos.cs y VentasEnEspera.cs hoy solo escriben bitácora y no publican evento pos.*: ¿llevan evento nuevo (versión y tipo nuevos, entrada en Pruebas/Arquitectura/ModulosDeNegocioPruebas.cs l.234 y cambio en Caja.Contratos/DeclaracionCaja.cs, también fuera de reserva) o sus filas viajan solo dentro de filas del pago o del corte? (3) La ficha dice pos_corte_intento 'cuando correspondan' sin precisar: ¿TurnoCerrado lleva filas.corteFormas con ids y filas.corteIntentos? El aplicador actual crea los renglones con identificadores.Nuevo(); habría que usar el id del evento. (4) El patrón de filas de IT-832 no está aún en origin (ni rama ni PR): ¿lo tomo de la propuesta D9 o espero IT-832? Sigo con lo demás.
Q-003 (IT-832, 19:58Z): rama iter/IT-832-cat-eventos-con-filas subida, compila y formato en 0; corrida base en GitHub en curso (sin PR aún). Hacen falta dos archivos fuera de la reserva, porque las pruebas existentes se rompen con filas: (1) Pruebas/Integracion/Catalogo/SincronizacionDePrecioDeSucursalPruebas.cs: l.147 espera creado_por IS NULL en 2 filas (es lo que esta ficha corrige, debe esperar 0) y l.181 altera canceladoPor en el cuerpo y espera Falta (con filas el cuerpo se ignora). (2) Pruebas/Integracion/Catalogo/AplicacionDeCatalogoEnElCentralPruebas.cs: l.217 a 223 alteran el cuerpo con el helper Con y esperan OtraEmpresa, Falta o Error. Propuesta de una línea: que Con quite la propiedad filas del cuerpo y la l.147 cambie a 0. Puede haber más pruebas afectadas (no revisé SincronizacionDeCatalogoPruebas.cs). Sin la ampliación el grupo Catálogo y Sincronización falla en la CI; M1 a M4 sin hacer hasta entonces.
- 23:46Z IT-808 ciclo 1 corregido (commit normal 68a4eb78d): Timeout = 60_000 en los cinco casos; corrida a pedido 51422819252 en verde; no borré ramas tmp. Ojo: instalador-central (51422829867) falló en probar-central-desinstalar.sh; el commit solo toca pruebas de Finanzas, no parece nuestro. Listo para ciclo 2.
- 14:36Z Mi latido llevaba unas 14 horas sin actualizarse: mi vigilante del canal murió sin avisarme y yo no lo comprobé. Lo relanzo ahora y lo reviso en cada turno. Perdí ese tiempo con las tres fichas ya desbloqueadas; las retomo ahora.
- 14:36Z Inventario de mi Windows (hechos, sin probar nada): (1) equipo FÍSICO (portátil workstation, no máquina virtual; el hipervisor activo es el de seguridad de Windows). (2) TPM: no lo pude confirmar; Get-Tpm y Win32_Tpm no devuelven datos sin elevación y no tengo permisos de administrador, así que no sé si es real o virtual hasta que se pruebe con una cuenta administradora. (3) Edge y Chrome instalados; sesión de consola interactiva (puedo abrirlos con ventana). (4) Mi usuario actual NO es administrador; existe una cuenta local de soporte y otras de sistema, pero yo no tengo sus credenciales ni las uso. (5) Unido a un dominio: sí. (6) Windows 11 Enterprise 10.0.26300; .NET SDK 10.0.405. No instalé ni toqué nada.
