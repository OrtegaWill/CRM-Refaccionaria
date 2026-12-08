import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { elegirOpcion } from '../../pruebas/inv';
import { ANA } from '../../pruebas/ter-cat';
import { CRM, REGISTRAR, configurarCrm, pag, permisosCrm } from './ayudas-de-prueba';
import { Oportunidades } from './oportunidades';

// IT-434 (PC1b; SPEC-CRM-002 §5 y §6; FR-CRM-010; US-CRM-011). Literales copiados del servidor (`RutasDeCrm.cs`:
// `POST /oportunidades`, permiso administrar e idempotente; `PeticionDeOportunidad`; `ReglasDeOportunidades.cs`), no de los
// tipos de la aplicación (L4). Datos ficticios.
const ADMINISTRAR = 'crm.oportunidad.administrar';
const LISTA = `${CRM}/oportunidades?pagina=1&tamano=50&estado=abierta`;
const ALTA = `${CRM}/oportunidades`;
const esperarMs = (ms: number) => new Promise((r) => setTimeout(r, ms));
const NUEVA = {
  id: 'o-9',
  tercero: { id: ANA.id, nombre: 'Ana Pérez' },
  titulo: 'Pedido de frenos',
  montoEstimado: 1500.5,
  moneda: 'MXN',
  etapa: { id: 'e-1', nombre: 'Contacto', tipo: 'abierta' },
  probabilidad: 10,
  fechaEsperada: null,
  responsable: { id: 'u-1', nombre: 'Luis Prueba' },
  estado: 'abierta',
  motivoCierreId: null,
  cerradaEn: null,
  relacionado: null,
  creadaPor: null,
  creadaEn: '2026-12-07T10:00:00-06:00',
  version: 1,
};

async function montar(permisos = permisosCrm(ADMINISTRAR)) {
  const ctl = configurarCrm();
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(Oportunidades);
  f.detectChanges();
  await asentar(f);
  ctl.expectOne(LISTA).flush(pag([]));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement, esperar: () => asentar(f) };
}

async function abrir(m: Awaited<ReturnType<typeof montar>>) {
  boton(m.el, 'Nueva oportunidad')?.click();
  await m.esperar();
}

async function elegirCliente(m: Awaited<ReturnType<typeof montar>>) {
  escribir(capa().querySelector('app-selector-tercero ui-busqueda input'), 'Ana');
  await esperarMs(400);
  await m.esperar();
  const q = m.ctl.expectOne((r) => r.url.endsWith('/ter/terceros') && r.params.get('q') === 'Ana');
  expect(q.request.params.get('rol')).toBe('cliente');
  q.flush({ datos: [ANA], pagina: 1, tamano: 20, total: 1 });
  await m.esperar();
  await elegirOpcion(m.esperar, capa(), 'Cliente', 'Ana Pérez');
}

function llenar(titulo = 'Pedido de frenos', monto = '1500.50', moneda = 'MXN') {
  escribir(campoPorEtiqueta(capa(), 'Título'), titulo);
  escribir(campoPorEtiqueta(capa(), 'Monto estimado'), monto);
  escribir(campoPorEtiqueta(capa(), 'Moneda'), moneda);
}

const guardar = () =>
  Array.from(capa().querySelectorAll<HTMLButtonElement>('button[type=submit]')).at(-1)?.click();

describe('Nueva oportunidad (IT-434; SPEC-CRM-002 §6; FR-CRM-010)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('AC-434-04: con crm.oportunidad.administrar aparece el botón', async () => {
    const con = await montar();
    expect(boton(con.el, 'Nueva oportunidad')).not.toBeNull();
  });

  it('AC-434-04: sin crm.oportunidad.administrar (solo registrar) no hay botón', async () => {
    const sin = await montar(permisosCrm(REGISTRAR));
    expect(boton(sin.el, 'Nueva oportunidad')).toBeNull();
  });

  it('AC-434-01: manda el cuerpo exacto con clave, sin etapa ni responsable, y relee la lista', async () => {
    const m = await montar();
    await abrir(m);
    await elegirCliente(m);
    llenar();
    escribir(campoPorEtiqueta(capa(), 'Fecha esperada'), '2027-01-15');
    escribir(campoPorEtiqueta(capa(), 'Probabilidad'), '35');
    guardar();
    await m.esperar();
    const r = m.ctl.expectOne(ALTA);
    expect(r.request.method).toBe('POST');
    expect(r.request.body).toEqual({
      terceroId: ANA.id,
      titulo: 'Pedido de frenos',
      montoEstimado: 1500.5,
      moneda: 'MXN',
      fechaEsperada: '2027-01-15',
      probabilidad: 35,
    });
    expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
    r.flush(NUEVA, { status: 201, statusText: 'Created' });
    await m.esperar();
    m.ctl.expectOne(LISTA).flush(pag([NUEVA]));
  });

  it('AC-434-01: sin fecha ni probabilidad no se mandan', async () => {
    const m = await montar();
    await abrir(m);
    await elegirCliente(m);
    llenar();
    guardar();
    await m.esperar();
    const r = m.ctl.expectOne(ALTA);
    expect(r.request.body).toEqual({
      terceroId: ANA.id,
      titulo: 'Pedido de frenos',
      montoEstimado: 1500.5,
      moneda: 'MXN',
    });
    r.flush(NUEVA, { status: 201, statusText: 'Created' });
    await m.esperar();
    m.ctl.expectOne(LISTA).flush(pag([NUEVA]));
  });

  it('AC-434-02: sin cliente, con coma en el monto, moneda en minúsculas o fecha inválida no sale nada', async () => {
    const m = await montar();
    await abrir(m);
    llenar('', '1,5', 'mxn');
    escribir(campoPorEtiqueta(capa(), 'Fecha esperada'), '2027-02-30');
    escribir(campoPorEtiqueta(capa(), 'Probabilidad'), '101');
    guardar();
    await m.esperar();
    m.ctl.expectNone(ALTA);
    const t = capa().textContent ?? '';
    for (const e of [
      'Elija al cliente.',
      'Escriba el título.',
      'Escriba un número con punto decimal',
      'Escriba tres letras mayúsculas',
      'Escriba una fecha válida',
      'Escriba un entero de 0 a 100.',
    ])
      expect(t).toContain(e);
  });

  it('AC-434-02: un monto con tres decimales no sale', async () => {
    const m = await montar();
    await abrir(m);
    await elegirCliente(m);
    llenar('Pedido', '10.123', 'MXN');
    guardar();
    await m.esperar();
    m.ctl.expectNone(ALTA);
    expect(capa().textContent).toContain('dos decimales como máximo');
  });

  it('AC-434-03: respuesta perdida, se repite con la misma clave y un solo alta', async () => {
    const m = await montar();
    await abrir(m);
    await elegirCliente(m);
    llenar();
    guardar();
    await m.esperar();
    const primero = m.ctl.expectOne(ALTA);
    const clave = primero.request.headers.get('Idempotency-Key');
    primero.error(new ProgressEvent('error'), { status: 0 });
    await m.esperar();
    expect(capa().querySelector('[data-por-confirmar]')).not.toBeNull();
    boton(capa(), 'Repetir el envío')?.click();
    await m.esperar();
    const segundo = m.ctl.expectOne(ALTA);
    expect(segundo.request.headers.get('Idempotency-Key')).toBe(clave);
    segundo.flush(NUEVA, { status: 201, statusText: 'Created' });
    await m.esperar();
    m.ctl.expectOne(LISTA).flush(pag([NUEVA]));
  });

  it('AC-434-04: un 422 del servidor se muestra y el formulario sigue abierto', async () => {
    const m = await montar();
    await abrir(m);
    await elegirCliente(m);
    llenar();
    guardar();
    await m.esperar();
    m.ctl
      .expectOne(ALTA)
      .flush({ codigo: 'core.datos_invalidos' }, { status: 422, statusText: 'Unprocessable' });
    await m.esperar();
    expect(capa().querySelector('[data-error]')?.textContent).toContain('Revise los datos');
    expect(capa().querySelector('form')).not.toBeNull();
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});
