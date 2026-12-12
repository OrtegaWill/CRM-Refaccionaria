import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  conSesion,
  escribir,
  limpiar,
  campoPorEtiqueta,
} from '../../pruebas/aplicacion';
import { ORDEN, TAL, configurarTaller, permisosTal } from './ayudas-de-prueba';
import { AutorizacionDelCliente } from './autorizacion';

const BASE = `${TAL}/ordenes/o-1`;
const linea = (id: string, descripcion: string, importe: number) => ({
  id,
  descripcion,
  importe,
  unidad: { clave: 'pza', nombre: 'Pieza' },
  cantidades: { presupuestada: 1, autorizada: 0, reservada: 0, porSurtir: 0 },
});
const PRESUPUESTO = {
  id: 'p-1',
  version: 2,
  estado: 'enviado',
  vigenteHasta: '2026-12-31',
  moneda: 'MXN',
  huella: 'h-2',
  lineas: [linea('l-1', 'Balata ficticia', 0.1), linea('l-2', 'Mano de obra ficticia', 0.2)],
};

async function montar(corrige: object | null = null) {
  const ctl = configurarTaller();
  await conSesion(ctl, permisosTal('tal.presupuesto.registrar_autorizacion'));
  const f = TestBed.createComponent(AutorizacionDelCliente);
  f.componentRef.setInput('orden', { ...ORDEN, estado: 'presupuestada' });
  f.componentRef.setInput('presupuesto', PRESUPUESTO);
  f.componentRef.setInput('corrige', corrige);
  const avisos: (number | null)[] = [];
  f.componentInstance.cambiada.subscribe((v) => avisos.push(v));
  f.detectChanges();
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement, avisos };
}
type Montaje = Awaited<ReturnType<typeof montar>>;
async function decidir(m: Montaje, id: string, autoriza: boolean) {
  m.el
    .querySelector<HTMLInputElement>(
      `[data-linea="${id}"] [${autoriza ? 'data-autoriza' : 'data-rechaza'}]`,
    )!
    .click();
  await asentar(m.f);
}
const calcular = (m: Montaje) => m.ctl.expectOne(`${BASE}/presupuestos/2/calcular`);
const total = (lineas: string[], n: number) => ({
  version: 2,
  lineas,
  moneda: 'MXN',
  total: n,
});
const registrar = (m: Montaje) =>
  m.el.querySelector<HTMLButtonElement>('[data-registrar]') as HTMLButtonElement;

/** Autoriza la primera línea, rechaza la segunda, por teléfono con nota. */
async function porTelefono(m: Montaje) {
  await decidir(m, 'l-1', true);
  calcular(m).flush(total(['l-1'], 0.12));
  await decidir(m, 'l-2', false);
  calcular(m).flush(total(['l-1'], 0.12));
  escribir(campoPorEtiqueta(m.el, 'Nombre de quien autoriza'), 'Persona Ficticia');
  boton(m.el, 'Teléfono')!.click();
  await asentar(m.f);
  escribir(m.el.querySelector('#observaciones-autorizacion'), 'Autorizó solo la balata');
  await asentar(m.f);
}

describe('Autorización del cliente (IT-534; SPEC-TAL-002 §6.1; BR-TAL-004; AC-TAL-04)', () => {
  afterEach(() => limpiar());

  it('el total es el del servidor; una respuesta atrasada no lo pisa (L27, L29)', async () => {
    const m = await montar();
    expect(registrar(m).disabled).toBe(true);
    await decidir(m, 'l-1', true);
    const primera = calcular(m);
    expect(primera.request.body).toEqual({ lineas: ['l-1'] });
    expect(primera.request.headers.get('Idempotency-Key')).toBeNull();
    await decidir(m, 'l-2', true);
    const segunda = calcular(m);
    segunda.flush(total(['l-1', 'l-2'], 0.3));
    primera.flush(total(['l-1'], 0.1));
    await asentar(m.f);
    expect(m.el.querySelector('[data-total]')!.textContent).toContain('$0.30');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('teléfono: exige la nota y manda el cuerpo exacto; enseña lo reservado y lo que falta', async () => {
    const m = await montar();
    await porTelefono(m);
    registrar(m).click();
    await asentar(m.f);
    const r = m.ctl.expectOne(`${BASE}/autorizaciones`);
    const cuerpo = r.request.body as Record<string, unknown>;
    expect(cuerpo).toEqual({
      autorizacionId: cuerpo['autorizacionId'],
      presupuestoVersion: 2,
      presupuestoHuella: 'h-2',
      resultado: 'parcial',
      lineasAutorizadas: ['l-1'],
      lineasRechazadas: ['l-2'],
      autorizo: 'Persona Ficticia',
      medio: 'telefono',
      observaciones: 'Autorizó solo la balata',
      version: 1,
    });
    r.flush(
      {
        autorizacion: {},
        ordenEstado: 'enEsperaRefaccion',
        totalAutorizado: 0.12,
        lineas: [
          { lineaId: 'l-1', estado: 'autorizada', autorizada: 1, reservada: 0, porSurtir: 1 },
        ],
        advertencias: [],
        version: 2,
      },
      { status: 201, statusText: 'Created' },
    );
    await asentar(m.f);
    const res = m.el.querySelector('[data-resultado]')!.textContent!;
    expect(res).toContain('En espera de refacción');
    expect(res).toContain('$0.12');
    expect(res).toContain('reservadas 0 · por surtir 1');
    expect(m.avisos).toEqual([2]);
  });

  it('mensaje: sin la captura no se registra; con ella la sube y la liga', async () => {
    const m = await montar();
    await decidir(m, 'l-1', false);
    await decidir(m, 'l-2', false);
    escribir(campoPorEtiqueta(m.el, 'Nombre de quien autoriza'), 'Persona Ficticia');
    boton(m.el, 'Mensaje')!.click();
    await asentar(m.f);
    expect(registrar(m).disabled).toBe(true);
    const entrada = m.el.querySelector<HTMLInputElement>('[data-archivo]')!;
    const archivo = new File(['x'], 'mensaje.png', { type: 'image/png' });
    Object.defineProperty(entrada, 'files', { value: [archivo], configurable: true });
    entrada.dispatchEvent(new Event('change'));
    await asentar(m.f);
    registrar(m).click();
    await asentar(m.f);
    const sube = m.ctl.expectOne((q) => q.url.endsWith('/core/archivos'));
    const form = sube.request.body as FormData;
    expect(form.get('entidad')).toBe('tal_orden_autorizacion');
    expect(form.get('entidadId')).toBe('o-1');
    sube.flush({ id: 'f-1' });
    await asentar(m.f);
    const r = m.ctl.expectOne(`${BASE}/autorizaciones`);
    expect(r.request.body).toMatchObject({
      resultado: 'rechazo',
      medio: 'mensaje',
      evidenciaArchivoId: 'f-1',
      lineasAutorizadas: [],
    });
  });

  it('cambiar la elección descarta el archivo de evidencia, también en la vista', async () => {
    const m = await montar();
    await decidir(m, 'l-1', false);
    await decidir(m, 'l-2', false);
    boton(m.el, 'Mensaje')!.click();
    await asentar(m.f);
    const entrada = m.el.querySelector<HTMLInputElement>('[data-archivo]')!;
    const archivo = new File(['x'], 'mensaje.png', { type: 'image/png' });
    let valor = 'mensaje.png';
    Object.defineProperty(entrada, 'files', { value: [archivo], configurable: true });
    Object.defineProperty(entrada, 'value', {
      get: () => valor,
      set: (v: string) => (valor = v),
      configurable: true,
    });
    entrada.dispatchEvent(new Event('change'));
    await asentar(m.f);
    expect(registrar(m).disabled).toBe(false);
    await decidir(m, 'l-1', true);
    calcular(m).flush(total(['l-1'], 0.12));
    await asentar(m.f);
    expect(registrar(m).disabled).toBe(true);
    expect(valor).toBe('');
  });

  it('respuesta perdida: el mismo cuerpo y la misma clave, sin poder cambiar la elección', async () => {
    const m = await montar();
    await porTelefono(m);
    registrar(m).click();
    await asentar(m.f);
    const primero = m.ctl.expectOne(`${BASE}/autorizaciones`);
    primero.error(new ProgressEvent('error'));
    await asentar(m.f);
    expect(registrar(m).disabled).toBe(true);
    expect(m.el.querySelector<HTMLFieldSetElement>('fieldset')!.disabled).toBe(true);
    m.el.querySelector<HTMLButtonElement>('[data-repetir-envio]')!.click();
    await asentar(m.f);
    const segundo = m.ctl.expectOne(`${BASE}/autorizaciones`);
    expect(segundo.request.headers.get('Idempotency-Key')).toBe(
      primero.request.headers.get('Idempotency-Key'),
    );
    expect(segundo.request.body).toEqual(primero.request.body);
  });

  it('409 de versión no vigente: se enseña la vigente y no se vuelve a enviar', async () => {
    const m = await montar();
    await porTelefono(m);
    registrar(m).click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${BASE}/autorizaciones`)
      .flush(
        { codigo: 'tal.presupuesto.version_no_vigente', versionVigente: 3 },
        { status: 409, statusText: 'x' },
      );
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-autorizacion]')!.textContent).toContain('es la 3');
    expect(registrar(m).disabled).toBe(true);
    expect(m.avisos).toEqual([null]);
  });

  it('corregir: parte de la decisión anterior y manda corrigeId y motivo', async () => {
    const m = await montar({
      id: 'z-1',
      autorizoNombre: 'Persona Ficticia',
      lineas: [
        { lineaId: 'l-1', decision: 'autorizada', cantidadAutorizada: 1 },
        { lineaId: 'l-2', decision: 'autorizada', cantidadAutorizada: 1 },
      ],
    });
    calcular(m).flush(total(['l-1', 'l-2'], 0.3));
    await decidir(m, 'l-2', false);
    calcular(m).flush(total(['l-1'], 0.12));
    boton(m.el, 'Teléfono')!.click();
    await asentar(m.f);
    escribir(m.el.querySelector('#observaciones-autorizacion'), 'Cambió de opinión');
    registrar(m).click();
    await asentar(m.f);
    m.ctl.expectNone(`${BASE}/autorizaciones`);
    escribir(m.el.querySelector('#motivo-correccion'), 'Capturé mal');
    await asentar(m.f);
    registrar(m).click();
    await asentar(m.f);
    const r = m.ctl.expectOne(`${BASE}/autorizaciones`);
    expect(r.request.body).toMatchObject({
      corrigeId: 'z-1',
      motivoCorreccion: 'Capturé mal',
      lineasAutorizadas: ['l-1'],
      lineasRechazadas: ['l-2'],
      resultado: 'parcial',
    });
  });
});
