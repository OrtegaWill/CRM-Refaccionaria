import { HttpTestingController } from '@angular/common/http/testing';
import { API } from './aplicacion';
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
  (s.querySelector('[role="combobox"]') as HTMLElement).click();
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
