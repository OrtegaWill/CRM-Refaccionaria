import { HttpErrorResponse } from '@angular/common/http';
import { MENSAJES_AUT } from '../automotriz/automotriz.mensajes';
import { MENSAJES_FIN } from '../finanzas/finanzas.mensajes';
import { MENSAJES_INV } from '../inventarios/inventarios.mensajes';
import { MENSAJES_POS } from '../pos/pos.mensajes';
import { MENSAJES_REP } from '../reportes/reportes.mensajes';
import { MENSAJES_COTIZACION } from '../ventas/cotizaciones.mensajes';
import { MENSAJES_VEN } from '../ventas/ventas.mensajes';
import { errorUi } from './administracion.errores';
import { MENSAJES_CORE } from './core.mensajes';

/** Códigos sin texto o con clave mal escrita, auditoría de mensajes del 2026-12-05 (IT-345). Literales propios. */
describe('errorUi: códigos de CORE sin texto (IT-345)', () => {
  const casos: [number, string, string][] = [
    [
      422,
      'core.serie.no_disponible',
      'No hay una serie de folios activa para este documento en la sucursal. Pida al administrador que la active en Series.',
    ],
    [
      422,
      'core.serie.con_folios',
      'La serie ya entregó folios: su prefijo y su longitud no se cambian. Cree otra serie o desactive esta.',
    ],
    [422, 'core.serie.prefijo_repetido', 'Otra serie de la empresa ya usa ese prefijo.'],
    [
      422,
      'core.asignacion.permiso_exige_alcance_de_empresa',
      'El rol tiene permisos que exigen alcance de toda la empresa. Asígnelo con alcance de empresa.',
    ],
    [
      422,
      'core.empresa.zona_con_operacion',
      'La zona horaria no se cambia cuando la empresa ya tiene operación fechada.',
    ],
    [
      422,
      'core.sucursal.zona_con_operacion',
      'La zona horaria de esta sucursal no se cambia cuando la empresa ya tiene operación fechada.',
    ],
  ];

  for (const [status, codigo, texto] of casos)
    it(`${codigo}: muestra su texto y no el genérico`, () => {
      const ui = errorUi(new HttpErrorResponse({ status, error: { codigo } }));
      expect(ui.mensaje).toBe(texto);
    });
});

describe('mensajes de módulo: códigos agregados (IT-345)', () => {
  const casos: [Readonly<Record<string, string>>, string, string][] = [
    [
      MENSAJES_POS,
      'pos.caja.dispositivo_invalido',
      'Esa PC no es de esta sucursal o está revocada.',
    ],
    [
      MENSAJES_FIN,
      'fin.abono.cambio_excede_efectivo',
      'El cambio solo sale del efectivo recibido. Deje el sobrante como saldo a favor o ajuste el pago.',
    ],
    [
      MENSAJES_INV,
      'inv.almacen.con_negativos_pendientes',
      'El almacén tiene existencias negativas por regularizar. Regularícelas antes de desactivarlo.',
    ],
    [
      MENSAJES_VEN,
      'ven.regla.vigencia_en_uso',
      'La regla ya se usó en ventas: la nueva vigencia debe seguir cubriendo esas fechas.',
    ],
    [
      MENSAJES_AUT,
      'aut.version.pendiente',
      'Ya hay otra versión pendiente. Espera a que termine, o actívala o descártala antes de cargar otra.',
    ],
    [
      MENSAJES_REP,
      'rep.alcance.demasiadas_filas',
      'Con todas las sucursales el reporte tiene demasiadas filas. Acorte el periodo o el filtro, o consulte una sucursal.',
    ],
  ];

  for (const [mapa, codigo, texto] of casos)
    it(`${codigo}: tiene su texto en español`, () => {
      expect(mapa[codigo]).toBe(texto);
    });

  it('pos.caja.dispositivo_no_valido ya no existe: la clave es pos.caja.dispositivo_invalido', () => {
    expect(MENSAJES_POS['pos.caja.dispositivo_no_valido']).toBeUndefined();
  });
});

/** IT-1276: textos de pantalla en usted, literales propios. */
describe('textos en usted (IT-1276)', () => {
  const casos: [number, string, string][] = [
    [400, 'core.cualquiera', 'Revise los datos e inténtelo de nuevo.'],
    [
      422,
      'core.catalogo.efectivo_con_turnos_abiertos',
      'No se puede desactivar una forma de pago en efectivo mientras haya turnos de caja abiertos. Haga el corte de esos turnos y vuelva a intentarlo.',
    ],
    [422, 'core.autorizacion.motivo_requerido', 'Escriba el motivo de la autorización.'],
  ];

  for (const [status, codigo, texto] of casos)
    it(`${status} ${codigo}: dice su texto en usted`, () => {
      const ui = errorUi(new HttpErrorResponse({ status, error: { codigo } }));
      expect(ui.mensaje).toBe(texto);
    });

  it('core.version_obsoleta de ventas y de cotizaciones, en usted', () => {
    expect(MENSAJES_VEN['core.version_obsoleta']).toBe(
      'Otra persona cambió este registro mientras usted lo editaba. Se recargó; revise y vuelva a guardar.',
    );
    expect(MENSAJES_COTIZACION['core.version_obsoleta']).toBe(
      'Otra persona cambió esta cotización mientras usted la editaba. Se recargó; revise y vuelva a guardar.',
    );
  });
});

/** Textos de administración y reportes que pasaron a usted (IT-1284). Literales propios. */
describe('Textos en usted de administración y reportes (IT-1284)', () => {
  it('sesión vencida y errores de exportación de REP', () => {
    expect(MENSAJES_CORE['core.sesion.no_valida']).toBe(
      'La sesión no es válida o venció. Inicie sesión de nuevo.',
    );
    expect(MENSAJES_REP['core.operacion.reintentable']).toBe(
      'El servidor estaba ocupado y no pudo terminar: vuelva a intentarlo.',
    );
    expect(MENSAJES_REP['rep.exportacion.error_interno']).toBe(
      'No se pudo generar el archivo por un error del sistema. Pida la exportación de nuevo; si se repite, avise a soporte.',
    );
  });
});
