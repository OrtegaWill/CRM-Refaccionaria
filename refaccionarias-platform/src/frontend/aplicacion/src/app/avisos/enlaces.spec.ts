import { TestBed } from '@angular/core/testing';
import { ENTORNO } from '@nucleo/configuracion/entorno';
import type { EnlaceDeAviso } from '@nucleo/avisos';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { RUTAS_DE_ENLACE, rutaDeEnlace } from './enlaces';

// IT-634 (AC-CRM-08; SPEC-CRM-002 §6.7; SPEC-CORE-003 §6.3). Literales de la ficha, no de la aplicación. Datos inventados.
const REGISTRAR = 'crm.actividad.registrar';
const TODAS = 'crm.actividad.consultar_todas';
const ADMINISTRAR = 'crm.oportunidad.administrar';

function mapaCon(opciones: {
  crm?: boolean;
  permisos?: readonly string[];
  modulos?: readonly string[];
  listos?: boolean;
}) {
  TestBed.configureTestingModule({
    providers: [
      { provide: ENTORNO, useValue: { banderas: { crm: opciones.crm ?? true } } },
      {
        provide: SesionServicio,
        useValue: {
          permisosListos: () => opciones.listos ?? true,
          permisos: () => (opciones.permisos ?? []).map((permiso) => ({ permiso, limite: null })),
          modulosDeLaPc: () => opciones.modulos ?? ['*'],
        },
      },
    ],
  });
  return TestBed.inject(RUTAS_DE_ENLACE);
}

const tarea = (id: string) => ({ tipo: 'crm.tarea', id }) as EnlaceDeAviso;
const oportunidad = (id: string) => ({ tipo: 'crm.oportunidad', id }) as EnlaceDeAviso;

describe('Enlaces de avisos de CRM (IT-634; AC-CRM-08)', () => {
  afterEach(() => TestBed.resetTestingModule());

  it('crm.tarea con registrar lleva a /seguimiento/tareas?id=', () => {
    const mapa = mapaCon({ permisos: [REGISTRAR] });
    expect(rutaDeEnlace(tarea('ta-1'), mapa)).toBe('/seguimiento/tareas?id=ta-1');
  });

  it('crm.tarea con solo consultar_todas también lleva (la subsección lo muestra con cualquiera de los dos)', () => {
    const mapa = mapaCon({ permisos: [TODAS] });
    expect(rutaDeEnlace(tarea('ta-1'), mapa)).toBe('/seguimiento/tareas?id=ta-1');
  });

  it('crm.oportunidad con administrar lleva a /seguimiento/oportunidades?id=', () => {
    const mapa = mapaCon({ permisos: [ADMINISTRAR] });
    expect(rutaDeEnlace(oportunidad('o-1'), mapa)).toBe('/seguimiento/oportunidades?id=o-1');
  });

  it('crm.oportunidad con solo registrar no lleva: la subsección de oportunidades pide administrar', () => {
    const mapa = mapaCon({ permisos: [REGISTRAR] });
    expect(rutaDeEnlace(oportunidad('o-1'), mapa)).toBeNull();
  });

  it('sin bandera crm no hay enlace, para ningún tipo', () => {
    const mapa = mapaCon({ crm: false, permisos: [REGISTRAR, ADMINISTRAR] });
    expect(rutaDeEnlace(tarea('ta-1'), mapa)).toBeNull();
    expect(rutaDeEnlace(oportunidad('o-1'), mapa)).toBeNull();
  });

  it('sin ningún permiso de CRM no hay enlace', () => {
    const mapa = mapaCon({ permisos: ['core.usuario.administrar'] });
    expect(rutaDeEnlace(tarea('ta-1'), mapa)).toBeNull();
  });

  it('módulo crm no admitido en la PC no hay enlace (IT-029, C4)', () => {
    const mapa = mapaCon({ permisos: [REGISTRAR, ADMINISTRAR], modulos: ['ven'] });
    expect(rutaDeEnlace(tarea('ta-1'), mapa)).toBeNull();
  });

  it('permisos todavía no listos no hay enlace', () => {
    const mapa = mapaCon({ permisos: [REGISTRAR], listos: false });
    expect(rutaDeEnlace(tarea('ta-1'), mapa)).toBeNull();
  });

  it('un tipo que el mapa no conoce no se adivina: sin enlace', () => {
    const mapa = mapaCon({ permisos: [REGISTRAR, ADMINISTRAR] });
    expect(rutaDeEnlace({ tipo: 'crm.otra', id: 'x' } as EnlaceDeAviso, mapa)).toBeNull();
    expect(rutaDeEnlace(null, mapa)).toBeNull();
  });

  it('el id viaja codificado en la dirección', () => {
    const mapa = mapaCon({ permisos: [REGISTRAR] });
    expect(rutaDeEnlace(tarea('a b&c'), mapa)).toBe('/seguimiento/tareas?id=a%20b%26c');
  });
});
