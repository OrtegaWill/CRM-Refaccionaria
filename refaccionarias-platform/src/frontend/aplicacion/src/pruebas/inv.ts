import { HttpTestingController } from '@angular/common/http/testing';
import { Injector, Provider } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { PRESENTADOR_DE_AUTORIZACION } from '@nucleo';
import { crearPresentador } from '../app/autorizacion/presentador';
import { API, boton, campoPorEtiqueta, configurar, escribir } from './aplicacion';
import { pagina } from './ter-cat';

/** Datos de prueba compartidos por las pantallas de INV (IT-030). Son inventados: ningún dato del negocio. */
export const INV = `${API}/inv`;

export const ALMACEN_A = {
  id: 'al-1',
  clave: 'AL1',
  nombre: 'Almacén de prueba uno',
  tipo: 'vendible',
  activo: true,
  version: 2,
};
export const ALMACEN_B = {
  id: 'al-2',
  clave: 'AL2',
  nombre: 'Almacén de prueba dos',
  tipo: 'noVendible',
  activo: true,
  version: 1,
};

/** Responde la lectura de almacenes que hacen los selectores y las tablas que solo traen el `almacenId`. */
export function responderAlmacenes(
  ctl: HttpTestingController,
  almacenes: object[] = [ALMACEN_A, ALMACEN_B],
): void {
  ctl.expectOne(`${INV}/almacenes?pagina=1&tamano=200`).flush(pagina(almacenes, 200));
}

export const SALDO_A = {
  conceptoId: 'c-1',
  codigo: 'COD-001',
  nombre: 'Concepto de prueba uno',
  almacenId: 'al-1',
  existencia: 10,
  reservado: 3,
  disponible: 7,
  enTransito: 2,
  costoPromedio: 12.3456,
  ultimoMovimientoId: 'mv-1',
};

export const PERMISOS_DE_INV = [
  'inv.existencia.consultar',
  'inv.movimiento.registrar',
  'inv.reserva.liberar',
  'inv.conteo.ejecutar',
  'inv.ajuste.solicitar',
  'inv.ajuste.autorizar',
  'inv.traspaso.solicitar',
  'inv.traspaso.autorizar',
  'inv.traspaso.recibir',
];

export const MOTIVO_A = {
  id: 'mo-1',
  clave: 'MT1',
  descripcion: 'Motivo de prueba uno',
  activo: true,
  version: 1,
  tipo: null,
};

/** Responde la lectura del catálogo de motivos de CORE que hacen los formularios de movimiento y de ajuste. */
export function responderMotivos(ctl: HttpTestingController, motivos: object[] = [MOTIVO_A]): void {
  ctl.expectOne((r) => r.url === `${API}/core/catalogos/motivos`).flush(pagina(motivos, 200));
}

/** Elige una opción de un `ui-selector` por el texto de su etiqueta y el de la opción, como lo haría una persona. */
export async function elegirOpcion(
  asentar: () => Promise<void>,
  raiz: ParentNode,
  etiqueta: string,
  opcion: string,
): Promise<void> {
  const s = Array.from(raiz.querySelectorAll('ui-selector')).find((x) =>
    (x.querySelector('.etiqueta')?.textContent ?? '').trim().startsWith(etiqueta),
  );
  if (!s) throw new Error(`No hay un selector «${etiqueta}»`);
  const combo = s.querySelector('[role="combobox"]') as HTMLElement;
  // Un combo que se escribe (diseño 2026-12) ya se abrió al escribir: otro clic lo cerraría.
  if (combo.getAttribute('aria-expanded') !== 'true') combo.click();
  await asentar();
  const o = Array.from(document.querySelectorAll('.cdk-overlay-container [role="option"]')).find(
    (x) => (x.textContent ?? '').trim().startsWith(opcion),
  );
  if (!o) throw new Error(`No hay la opción «${opcion}»`);
  (o as HTMLElement).click();
  await asentar();
}

export const CONCEPTO_A = {
  id: 'c-1',
  tipo: 'producto',
  codigo: 'COD-001',
  nombre: 'Concepto de prueba uno',
  descripcion: null,
  categoriaId: null,
  marcaId: null,
  unidadMedidaId: 'un-1',
  manejaExistencias: true,
  estado: 'activo',
  sustitutoId: null,
  codigos: [],
  impuestoIds: [],
  version: 1,
  creadoEn: '2026-12-01T10:00:00-06:00',
};

/** El presentador real del 428 (el diálogo de autorización), con la bandera `core002` encendida. */
export const CON_AUTORIZACION: { banderas: { core002: true } } = { banderas: { core002: true } };
export const PRESENTADOR_REAL: Provider = {
  provide: PRESENTADOR_DE_AUTORIZACION,
  useFactory: () => crearPresentador(TestBed.inject(Injector)),
};

export const R428 = { status: 428, statusText: 'Precondition Required' };
const espera = (ms = 20) => new Promise<void>((r) => setTimeout(r, ms));

export function solicitud428(accion: string, valorSolicitado: number, unidad = 'cantidad') {
  return {
    tipo: 'requiere-autorizacion',
    solicitudId: 'sol-1',
    accion,
    motivoRequerido: false,
    valorSolicitado,
    unidad,
    limiteUsuario: 0,
  };
}

/**
 * Atiende un 428 con el interceptor real: responde la primera petición con 428, autoriza en el diálogo con otra persona
 * y devuelve el reenvío (con `autorizacionId` y la misma clave) para que la prueba lo responda.
 */
export async function atender428(
  ctl: HttpTestingController,
  url: string,
  solicitud: object,
): Promise<{
  clave: string | null;
  cuerpoOriginal: unknown;
  reenvio: ReturnType<HttpTestingController['expectOne']>;
}> {
  const primera = ctl.expectOne(url);
  const clave = primera.request.headers.get('Idempotency-Key');
  const cuerpoOriginal = primera.request.body;
  primera.flush(solicitud, R428);
  for (let i = 0; i < 100 && !document.querySelector('.ui-dialogo'); i++) await espera(5);
  await espera(30);
  const d = document.querySelector('.ui-dialogo') as HTMLElement;
  escribir(campoPorEtiqueta(d, 'Acceso del autorizador'), 'jefe');
  escribir(campoPorEtiqueta(d, 'Contraseña del autorizador'), 'contrasena-del-jefe');
  boton(d, 'Autorizar')?.click();
  await espera();
  ctl
    .expectOne(`${API}/core/autorizaciones/sol-1/aprobar`)
    .flush({ id: 'sol-1', estado: 'aprobada' });
  await espera();
  return { clave, cuerpoOriginal, reenvio: ctl.expectOne(url) };
}

/** `configurar()` con el interceptor real del 428 y su diálogo cuando se pide. */
export function configurarInv(con428 = false) {
  return con428 ? configurar([], CON_AUTORIZACION, [PRESENTADOR_REAL]) : configurar();
}

/**
 * Busca un cliente o proveedor en el `app-selector-tercero` de `raiz` y devuelve la petición de esa búsqueda (para
 * responderla). Sirve con el combo del diseño 2026-12 (se escribe en el mismo combo y ya pide la lista al abrir) y con el
 * cuadro de búsqueda aparte de antes. Solo toma la petición con lo escrito, no la lista inicial de otro combo.
 */
export async function terceroBuscado(
  raiz: ParentNode,
  texto: string,
  asentar: () => Promise<void>,
  ctl: HttpTestingController,
) {
  const anfitrion = raiz.querySelector('app-selector-tercero');
  const campo =
    anfitrion?.querySelector('ui-busqueda input') ??
    anfitrion?.querySelector('ui-selector input[role="combobox"]') ??
    null;
  if (!campo) throw new Error('No hay un selector de tercero con dónde escribir');
  (campo as HTMLElement).focus();
  escribir(campo, texto);
  await new Promise((r) => setTimeout(r, 400));
  await asentar();
  const q = ctl.match((r) => r.url === `${API}/ter/terceros` && r.params.get('q') === texto);
  if (q.length !== 1) throw new Error(`Se esperaba una búsqueda de «${texto}» y hubo ${q.length}`);
  return q[0];
}
