import { TestBed } from '@angular/core/testing';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  conSesion,
  escribir,
  limpiar,
  respuestaDeInicio,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { CRM, PENDIENTES, REGISTRAR, TODAS, configurarCrm, permisosCrm } from './ayudas-de-prueba';
import { Indicadores } from './indicadores';

// La fecha de la sucursal la da /pendientes (literales propios: febrero de un año bisiesto, lejos del reloj de la PC).
const URL1 = `${CRM}/indicadores?desde=2028-02-01&hasta=2028-02-29`;
// El reloj de la PC de la prueba que lo usa, fijo en el último instante de un mes (F-5), con sus literales propios.
const RELOJ_PC = new Date(2027, 3, 30, 23, 59, 59, 999);
const URL_PC = `${CRM}/indicadores?desde=2027-04-01&hasta=2027-04-30`;
const DATOS = {
  periodo: { desde: '2028-02-01', hasta: '2028-02-29', zona: 'America/Mexico_City' },
  tareas: {
    abiertas: 7,
    vencidas: 3,
    porResponsable: [
      { responsable: { id: 'u-1', nombre: 'Luis Prueba' }, abiertas: 4, vencidas: 2 },
      { responsable: { id: 'u-2', nombre: 'Marta Prueba' }, abiertas: 3, vencidas: 1 },
    ],
  },
  documentos: [
    {
      tipo: 'ven.cotizacion',
      titulo: 'Cotizaciones',
      convertidas: 3,
      vencidas: 1,
      perdidas: 0,
      cerradas: 4,
      conversion: 75,
    },
  ],
  oportunidadesPorEtapa: [
    { etapa: { id: 'e-1', nombre: 'Contacto', tipo: 'abierta' }, orden: 1, oportunidades: 5 },
    { etapa: { id: 'e-2', nombre: 'Cotizada', tipo: 'abierta' }, orden: 2, oportunidades: 2 },
  ],
  clientesSinCompra: null,
};
const SIN_COMPRA = {
  dias: 45,
  total: 2,
  pagina: 1,
  tamano: 50,
  elementos: [
    {
      terceroId: 'c-1',
      nombre: 'Ana Pérez',
      ultimaCompra: { folio: 'V-000007', fecha: '2026-09-10', total: 1250.5, moneda: 'MXN' },
    },
    { terceroId: 'c-2', nombre: 'Mario Prueba', ultimaCompra: null },
  ],
};

async function montar(permisos = permisosCrm(REGISTRAR, TODAS)) {
  const ctl = configurarCrm();
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(Indicadores);
  f.detectChanges();
  await asentar(f);
  if (permisos.some((p) => p.permiso === TODAS)) {
    ctl.expectOne(`${CRM}/pendientes`).flush({ ...PENDIENTES, fecha: '2028-02-10' });
    await asentar(f);
  }
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Indicadores (IT-061; SPEC-CRM-001 §6.1, ruta 13; P20)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
    vi.useRealTimers();
  });

  it('abre en el mes en curso y muestra las cifras del servidor tal cual', async () => {
    const m = await montar();
    m.ctl.expectOne(URL1).flush(DATOS);
    await asentar(m.f);
    expect(m.el.querySelector('[data-tarjeta-vencidas]')?.textContent).toContain('3');
    expect(m.el.querySelector('[data-tarjeta-conversion]')?.textContent).toContain('75 %');
    expect(m.el.textContent).toContain('Luis Prueba');
    expect(m.el.textContent).toContain('Marta Prueba');
  });

  it('el mes en curso sale de la fecha de la sucursal, no del reloj de la PC', async () => {
    const m = await montar();
    m.ctl.expectOne(URL1).flush(DATOS);
    await asentar(m.f);
    // Diseño 2026-12: las fechas llevan calendario (app-campo-fecha); se leen por su etiqueta.
    expect((campoPorEtiqueta(m.el, 'Desde (AAAA-MM-DD)') as HTMLInputElement).value).toBe(
      '2028-02-01',
    );
    expect((campoPorEtiqueta(m.el, 'Hasta (AAAA-MM-DD)') as HTMLInputElement).value).toBe(
      '2028-02-29',
    );
  });

  it('si no se sabe la fecha de la sucursal, el mes sale del reloj de la PC y se puede cambiar', async () => {
    // Solo la fecha es falsa: los temporizadores siguen siendo los reales.
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(RELOJ_PC);
    const ctl = configurarCrm();
    await conSesion(ctl, permisosCrm(REGISTRAR, TODAS));
    const f = TestBed.createComponent(Indicadores);
    f.detectChanges();
    await asentar(f);
    ctl.expectOne(`${CRM}/pendientes`).flush({}, { status: 500, statusText: 'x' });
    await asentar(f);
    ctl.expectOne(URL_PC).flush(DATOS);
  });

  it('IT-326, BR-CORE-003: con el cambio de contraseña obligatorio no pide pendientes ni indicadores; al cambiarla, sí', async () => {
    const ctl = configurarCrm();
    const sesion = TestBed.inject(SesionServicio);
    const p = sesion.iniciar('ana', 'provisional');
    ctl
      .expectOne(`${API}/core/sesiones`)
      .flush({ ...respuestaDeInicio(), debeCambiarContrasena: true });
    await p;
    ctl.expectOne(`${API}/core/sesiones/permisos`).flush({
      permisos: permisosCrm(REGISTRAR, TODAS),
    });
    const f = TestBed.createComponent(Indicadores);
    f.detectChanges();
    await asentar(f);
    ctl.expectNone(`${CRM}/pendientes`);
    ctl.expectNone((r) => r.url === `${CRM}/indicadores`);
    const cambio = sesion.cambiarContrasena('provisional', 'abcd');
    ctl
      .expectOne(`${API}/core/sesiones/contrasena`)
      .flush(null, { status: 204, statusText: 'No Content' });
    await cambio;
    await asentar(f);
    ctl.expectOne(`${CRM}/pendientes`).flush({ ...PENDIENTES, fecha: '2028-02-10' });
    await asentar(f);
    ctl.expectOne(URL1).flush(DATOS);
    await asentar(f);
    expect(
      (f.nativeElement as HTMLElement).querySelector('[data-tarjeta-vencidas]'),
    ).not.toBeNull();
  });

  it('conversion null es «Sin cierres», no un cero', async () => {
    const m = await montar();
    m.ctl.expectOne(URL1).flush({
      ...DATOS,
      documentos: [
        { ...DATOS.documentos[0], convertidas: 0, vencidas: 0, cerradas: 0, conversion: null },
      ],
    });
    await asentar(m.f);
    const t = m.el.querySelector('[data-tarjeta-conversion]')?.textContent ?? '';
    expect(t).toContain('Sin cierres');
    expect(t).not.toContain('0 %');
  });

  it('un error no se pinta como ceros: aviso con «Reintentar»', async () => {
    const m = await montar();
    m.ctl.expectOne(URL1).flush({}, { status: 500, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error]')).not.toBeNull();
    expect(m.el.querySelector('[data-tarjeta-vencidas]')).toBeNull();
    boton(m.el, 'Reintentar')?.click();
    await asentar(m.f);
    m.ctl.expectOne(URL1).flush(DATOS);
  });

  it('un periodo de más de 366 días no sale y se explica en su campo', async () => {
    const m = await montar();
    m.ctl.expectOne(URL1).flush(DATOS);
    await asentar(m.f);
    const campos = [
      campoPorEtiqueta(m.el, 'Desde (AAAA-MM-DD)') as HTMLInputElement,
      campoPorEtiqueta(m.el, 'Hasta (AAAA-MM-DD)') as HTMLInputElement,
    ];
    campos[0].value = '2025-01-01';
    campos[0].dispatchEvent(new Event('input', { bubbles: true }));
    campos[1].value = '2026-12-31';
    campos[1].dispatchEvent(new Event('input', { bubbles: true }));
    boton(m.el, 'Consultar')?.click();
    await asentar(m.f);
    m.ctl.expectNone((r) => r.url === `${CRM}/indicadores`);
    expect(m.el.textContent).toContain('El periodo no puede pasar de 366 días.');
  });

  // ---- IT-439 (PC2; SPEC-CRM-002 §6 puntos 5 y 6; IT-435): literales de `RutasDeCrm.cs` y `Seguimiento.cs` ----
  const campoN = (el: HTMLElement) => campoPorEtiqueta(el, 'Clientes sin compra en');
  const consultarN = async (m: Awaited<ReturnType<typeof montar>>, n: string) => {
    m.ctl.expectOne(URL1).flush(DATOS);
    await asentar(m.f);
    escribir(campoN(m.el), n);
    boton(m.el, 'Consultar')?.click();
    await asentar(m.f);
  };

  it('CP-PC2-05: muestra las oportunidades abiertas por etapa', async () => {
    const m = await montar();
    m.ctl.expectOne(URL1).flush(DATOS);
    await asentar(m.f);
    const t = m.el.querySelector('[data-por-etapa]')?.textContent ?? '';
    expect(t).toContain('Contacto');
    expect(t).toContain('Cotizada');
    expect(t).toContain('5');
    expect(m.el.querySelector('[data-sin-compra]')).toBeNull();
  });

  it('CP-CRM-304: sin N, la primera consulta no manda diasSinCompra ni paginación y N no tiene valor por omisión', async () => {
    const m = await montar();
    const r = m.ctl.expectOne(URL1);
    expect(r.request.params.has('diasSinCompra')).toBe(false);
    expect(r.request.params.has('pagina')).toBe(false);
    r.flush(DATOS);
    await asentar(m.f);
    expect(campoN(m.el)?.value).toBe('');
  });

  it('CP-CRM-304: N con valor manda diasSinCompra, pagina y tamano', async () => {
    const m = await montar();
    await consultarN(m, '45');
    const r = m.ctl.expectOne(`${URL1}&diasSinCompra=45&pagina=1&tamano=50`);
    r.flush({ ...DATOS, clientesSinCompra: SIN_COMPRA });
    await asentar(m.f);
    const t = m.el.querySelector('[data-sin-compra]')?.textContent ?? '';
    expect(t).toContain('Ana Pérez');
    expect(t).toContain('V-000007');
    expect(t).toContain('1,250.50 MXN');
    expect(t).toContain('10/09/2026');
    expect(t).toContain('Mario Prueba');
    expect(t).toContain('Nunca compró');
    expect(m.el.querySelector('[data-sin-compra-resumen]')?.textContent).toContain('2 clientes');
  });

  it('CP-CRM-304: N en blanco, 0, negativo, con coma o decimal no sale y se explica', async () => {
    const m = await montar();
    m.ctl.expectOne(URL1).flush(DATOS);
    await asentar(m.f);
    for (const malo of ['0', '-5', '1,5', '2.5', 'abc']) {
      escribir(campoN(m.el), malo);
      boton(m.el, 'Consultar')?.click();
      await asentar(m.f);
      m.ctl.expectNone((r) => r.url === `${CRM}/indicadores`);
      expect(m.el.textContent).toContain('Escriba un número entero de días');
    }
    // En blanco: vuelve a la consulta sin N.
    escribir(campoN(m.el), '');
    boton(m.el, 'Consultar')?.click();
    await asentar(m.f);
    expect(m.ctl.expectOne(URL1).request.params.has('diasSinCompra')).toBe(false);
  });

  it('CP-PC2-05: sin módulo de compras (clientesSinCompra nulo) lo dice y no inventa una lista', async () => {
    const m = await montar();
    await consultarN(m, '30');
    m.ctl.expectOne(`${URL1}&diasSinCompra=30&pagina=1&tamano=50`).flush(DATOS);
    await asentar(m.f);
    expect(m.el.querySelector('[data-sin-compra-no-disponible]')).not.toBeNull();
    expect(m.el.querySelector('[data-sin-compra]')).toBeNull();
  });

  it('CP-PC2-05: un error al pedir N no pinta cifras viejas', async () => {
    const m = await montar();
    await consultarN(m, '30');
    m.ctl
      .expectOne(`${URL1}&diasSinCompra=30&pagina=1&tamano=50`)
      .flush({ codigo: 'core.datos_invalidos' }, { status: 422, statusText: 'Unprocessable' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error]')).not.toBeNull();
    expect(m.el.querySelector('[data-por-etapa]')).toBeNull();
  });

  it('sin consultar_todas no se consulta nada', async () => {
    const m = await montar(permisosCrm(REGISTRAR));
    expect(m.el.textContent).toContain('No tienes permiso para ver los indicadores');
    m.ctl.expectNone((r) => r.url === `${CRM}/indicadores`);
  });

  it('axe', async () => {
    const m = await montar();
    m.ctl.expectOne(URL1).flush(DATOS);
    await asentar(m.f);
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});
