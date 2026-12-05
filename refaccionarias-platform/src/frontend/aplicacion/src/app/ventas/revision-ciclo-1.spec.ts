import { Injector } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { PRESENTADOR_DE_AUTORIZACION } from '@nucleo';
import { BUSCADOR_DE_MOSTRADOR } from '@nucleo/ventas';
import type { ResultadoApi, RespuestaDeMostrador } from '@nucleo/ventas';
import { anotarCobro } from '@nucleo/pos';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  configurar,
  escribir,
  limpiar,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import {
  PERMISOS_DE_CAJA,
  PERMISOS_DE_VENTA,
  POS,
  PRODUCTOS,
  TURNO_ABIERTO,
  VEN,
  calculoDePrueba,
  conBuscador,
  pulsar,
  responderCalculos,
  responderFormas,
} from '../../pruebas/ven';
import { crearPresentador } from '../autorizacion/presentador';
import { TurnoActual } from './turno-actual';
import { VentaMostrador } from './venta-mostrador';

const tick = (ms = 0) => new Promise((r) => setTimeout(r, ms));

/** Un buscador cuyas respuestas llegan cuando la prueba lo decide. */
function diferido() {
  const pendientes: { q: string; resolver: (r: ResultadoApi<RespuestaDeMostrador>) => void }[] = [];
  const respuesta = (q: string): ResultadoApi<RespuestaDeMostrador> => {
    const datos = PRODUCTOS.filter((p) => p.codigo.toLowerCase() === q.toLowerCase()).map(
      ({ conceptoId, codigo, nombre }) => ({ conceptoId, codigo, nombre }),
    );
    return { ok: true, valor: { datos, total: datos.length } };
  };
  return {
    pendientes,
    resolverTodas: (alReves = false) => {
      const lista = alReves ? [...pendientes].reverse() : pendientes;
      for (const p of lista) p.resolver(respuesta(p.q));
    },
    proveedor: {
      provide: BUSCADOR_DE_MOSTRADOR,
      useValue: {
        buscar: (q: string) =>
          new Promise<ResultadoApi<RespuestaDeMostrador>>((resolver) =>
            pendientes.push({ q, resolver }),
          ),
      },
    },
  };
}

async function montar(extra: Parameters<typeof configurar>[2] = [], p = PERMISOS_DE_VENTA) {
  const ctl = configurar([], { banderas: { venPos: true, core002: true } }, [
    conBuscador(),
    ...extra,
  ]);
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(VentaMostrador);
  f.detectChanges();
  ctl.expectOne(`${POS}/turnos/actual`).flush(TURNO_ABIERTO);
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
type M = Awaited<ReturnType<typeof montar>>;
const campo = (m: M) => m.el.querySelector('ui-busqueda input') as HTMLInputElement;
const leer = (m: M, codigo: string) => {
  escribir(campo(m), codigo);
  pulsar('Enter', campo(m));
};
const lineas = (m: M) =>
  Array.from(m.el.querySelectorAll('[data-linea]')).map((l) => ({
    codigo: l.querySelector('.codigo')?.textContent?.trim(),
    cantidad: (l.querySelector('input') as HTMLInputElement).value,
  }));

describe('Lector rápido: la cola de lectura en la pantalla (IT-033, revisión ciclo 1)', () => {
  afterEach(() => {
    limpiar();
    localStorage.clear();
  });

  it('dos códigos antes de la primera respuesta dejan las dos lecturas: el mismo código dos veces suma 2', async () => {
    const d = diferido();
    const m = await montar([d.proveedor]);
    leer(m, 'COD-001');
    leer(m, 'COD-001');
    await asentar(m.f);
    // El campo quedó libre en cuanto se leyó cada código.
    expect(campo(m).value).toBe('');
    expect(d.pendientes).toHaveLength(2);
    d.resolverTodas();
    await asentar(m.f);
    responderCalculos(m.ctl);
    await asentar(m.f);
    expect(lineas(m)).toEqual([{ codigo: 'COD-001', cantidad: '2' }]);
  });

  it('20 códigos seguidos con respuestas revueltas: los 20 entran, ninguno se pierde', async () => {
    const d = diferido();
    const m = await montar([d.proveedor]);
    for (let i = 0; i < 20; i++) leer(m, PRODUCTOS[i % 5].codigo);
    await asentar(m.f);
    expect(d.pendientes).toHaveLength(20);
    d.resolverTodas(true);
    await asentar(m.f);
    responderCalculos(m.ctl);
    await asentar(m.f);
    expect(lineas(m)).toEqual(PRODUCTOS.map((p) => ({ codigo: p.codigo, cantidad: '4' })));
  });

  it('un código que no existe no detiene a los siguientes y queda a la vista hasta atenderlo', async () => {
    const d = diferido();
    const m = await montar([d.proveedor]);
    leer(m, 'NO-EXISTE');
    leer(m, 'COD-002');
    await asentar(m.f);
    d.resolverTodas();
    await asentar(m.f);
    responderCalculos(m.ctl);
    await asentar(m.f);
    expect(lineas(m)).toEqual([{ codigo: 'COD-002', cantidad: '1' }]);
    const l = m.el.querySelector('[data-estado="sin-resultados"]');
    expect(l?.textContent).toContain('NO-EXISTE');
    expect(l?.textContent).toContain('No se agregó nada');
    // Mientras no se atienda, no se cobra (ni con F9 ni con el botón).
    expect((m.el.querySelector('[data-cobrar]') as HTMLButtonElement).disabled).toBe(true);
    pulsar('F9');
    await asentar(m.f);
    expect(document.querySelector('app-cobro-dialogo')).toBeNull();
    expect(m.el.querySelector('[data-error-accion]')?.textContent).toContain(
      'Resuélvelos antes de cobrar',
    );
    (boton(m.el, 'Descartar NO-EXISTE') as HTMLButtonElement).click();
    await asentar(m.f);
    expect(m.el.querySelector('[data-lectura]')).toBeNull();
    expect((m.el.querySelector('[data-cobrar]') as HTMLButtonElement).disabled).toBe(false);
  });

  it('una búsqueda que falla por red queda con su error y se puede reintentar', async () => {
    const d = diferido();
    const m = await montar([d.proveedor]);
    leer(m, 'COD-001');
    await asentar(m.f);
    d.pendientes[0].resolver({
      ok: false,
      error: { clase: 'sin-red', mensaje: 'Sin conexión con el servidor.', recargar: false },
    });
    await asentar(m.f);
    expect(m.el.querySelector('[data-estado="error"]')?.textContent).toContain('Sin conexión');
    expect(lineas(m)).toEqual([]);
    (boton(m.el, 'Reintentar COD-001') as HTMLButtonElement).click();
    await asentar(m.f);
    d.pendientes[1].resolver(
      d.pendientes[1]
        ? {
            ok: true,
            valor: {
              datos: [{ conceptoId: 'c-1', codigo: 'COD-001', nombre: 'Concepto de prueba uno' }],
              total: 1,
            },
          }
        : (undefined as never),
    );
    await asentar(m.f);
    responderCalculos(m.ctl);
    await asentar(m.f);
    expect(lineas(m)).toEqual([{ codigo: 'COD-001', cantidad: '1' }]);
  });

  it('con una lectura todavía esperando respuesta no se puede cobrar', async () => {
    const d = diferido();
    const m = await montar([d.proveedor]);
    leer(m, 'COD-001');
    await asentar(m.f);
    pulsar('F9');
    await asentar(m.f);
    expect(document.querySelector('app-cobro-dialogo')).toBeNull();
  });
});

describe('Reintento tras una respuesta perdida con 401 y 403 (IT-033, revisión ciclo 1)', () => {
  afterEach(() => {
    limpiar();
    localStorage.clear();
  });

  async function conRespuestaPerdida() {
    const m = await montar();
    leer(m, 'COD-001');
    await asentar(m.f);
    responderCalculos(m.ctl);
    await asentar(m.f);
    pulsar('F9');
    await asentar(m.f);
    responderFormas(m.ctl);
    await asentar(m.f);
    (capa().querySelector('app-cobro-dialogo form') as HTMLFormElement).requestSubmit();
    await asentar(m.f);
    const original = m.ctl.expectOne(`${POS}/ventas`);
    original.error(new ProgressEvent('error'));
    await asentar(m.f);
    return { m, original };
  }

  it.each([
    [401, { codigo: 'core.sesion.no_valida' }],
    [403, { codigo: 'core.permiso.denegado' }],
  ])(
    'un %i al reintentar no dice nada del envío original: sigue por confirmar y se repite con la misma clave',
    async (status, cuerpo) => {
      const { m, original } = await conRespuestaPerdida();
      (m.el.querySelector('[data-reintentar]') as HTMLButtonElement).click();
      await asentar(m.f);
      const r1 = m.ctl.expectOne(`${POS}/ventas`);
      expect(r1.request.headers.get('Idempotency-Key')).toBe(
        original.request.headers.get('Idempotency-Key'),
      );
      r1.flush(cuerpo, { status, statusText: 'x' });
      await asentar(m.f);
      // La renovación de sesión que el interceptor pueda intentar no cambia lo que se ve.
      m.ctl
        .match(`${API}/core/sesiones/renovar`)
        .forEach((q) => q.flush({}, { status: 401, statusText: 'x' }));
      await asentar(m.f);
      expect(m.el.querySelector('[data-por-confirmar]')).not.toBeNull();
      expect(m.el.querySelector('[data-registrado]')).toBeNull();
      expect((m.el.querySelector('[data-cobrar]') as HTMLButtonElement).disabled).toBe(true);
      // Y se puede repetir otra vez: misma clave, mismo cuerpo.
      (m.el.querySelector('[data-reintentar]') as HTMLButtonElement).click();
      await asentar(m.f);
      const r2 = m.ctl.expectOne(`${POS}/ventas`);
      expect(r2.request.headers.get('Idempotency-Key')).toBe(
        original.request.headers.get('Idempotency-Key'),
      );
      expect(r2.request.body).toEqual(original.request.body);
    },
  );
});

describe('El 428 de la venta con el interceptor real (IT-033, revisión ciclo 1; DEC-137)', () => {
  afterEach(() => {
    limpiar();
    localStorage.clear();
  });

  it('abre el diálogo de autorización, autoriza aquí y reenvía la MISMA venta con autorizacionId en la raíz y la misma clave', async () => {
    const m = await montar([
      {
        provide: PRESENTADOR_DE_AUTORIZACION,
        useFactory: () => crearPresentador(TestBed.inject(Injector)),
      },
    ]);
    leer(m, 'COD-001');
    await asentar(m.f);
    responderCalculos(m.ctl);
    await asentar(m.f);
    pulsar('F9');
    await asentar(m.f);
    responderFormas(m.ctl);
    await asentar(m.f);
    (capa().querySelector('app-cobro-dialogo form') as HTMLFormElement).requestSubmit();
    await asentar(m.f);
    const q1 = m.ctl.expectOne(`${POS}/ventas`);
    q1.flush(
      {
        tipo: 'requiere-autorizacion',
        solicitudId: 'sol-1',
        accion: 'ven.descuento.autorizar',
        motivoRequerido: false,
        valorSolicitado: 15,
        unidad: 'porcentaje',
        limiteUsuario: 0,
      },
      { status: 428, statusText: 'x' },
    );
    for (let i = 0; i < 100 && !document.querySelector('.ui-dialogo [data-accion]'); i++)
      await tick(5);
    await tick(30);
    const d = document
      .querySelector('.ui-dialogo [data-accion]')
      ?.closest('.ui-dialogo') as HTMLElement;
    expect(d).not.toBeNull();
    escribir(campoPorEtiqueta(d, 'Acceso del autorizador'), 'jefe');
    escribir(campoPorEtiqueta(d, 'Contraseña del autorizador'), 'contrasena-ficticia-123');
    boton(d, 'Autorizar')?.click();
    await tick(30);
    m.ctl
      .expectOne(`${API}/core/autorizaciones/sol-1/aprobar`)
      .flush({ id: 'sol-1', estado: 'aprobada' });
    await tick(30);
    const q2 = m.ctl.expectOne(`${POS}/ventas`);
    expect(q2.request.body).toEqual({ ...q1.request.body, autorizacionId: 'sol-1' });
    expect(JSON.stringify(q2.request.body)).not.toContain('autorizacionIds');
    expect(q2.request.headers.get('Idempotency-Key')).toBe(
      q1.request.headers.get('Idempotency-Key'),
    );
    q2.flush({
      id: 'doc',
      folio: 'A-000900',
      estado: 'confirmado',
      moneda: 'MXN',
      preciosConImpuesto: false,
      subtotal: 100,
      descuentoTotal: 0,
      impuestos: 16,
      total: 116,
      aCredito: false,
      importeACredito: 0,
      importePagado: 116,
      cambio: 0,
      saldoPorPagar: 0,
      lineas: [],
      version: 1,
      turnoId: 't-1',
      pagos: [],
    });
    await asentar(m.f);
    expect(capa().textContent).toContain('A-000900');
  });
});

describe('Dos pestañas y el cierre del turno con un cobro por confirmar (IT-033, revisión ciclo 1)', () => {
  afterEach(() => {
    limpiar();
    localStorage.clear();
  });
  const CLAVE = 'pos.diario-de-cobros';
  const deOtra = (latido: number) =>
    localStorage.setItem(
      CLAVE,
      JSON.stringify([
        {
          usuarioId: 'ana',
          tipo: 'venta',
          clave: 'k-ajena',
          documentoId: 'doc-ajeno',
          pagoIds: ['pg-ajeno'],
          dueno: 'otra-pestana',
          latido,
        },
      ]),
    );

  it('la pestaña B no consulta ni borra el cobro en curso de la A, aunque el servidor diría 404', async () => {
    deOtra(Date.now());
    const m = await montar();
    await asentar(m.f);
    m.ctl.expectNone(`${VEN}/documentos/doc-ajeno`);
    expect(JSON.parse(localStorage.getItem(CLAVE) ?? '[]')).toHaveLength(1);
    expect(m.el.querySelector('[data-otra-pestana]')).not.toBeNull();
  });

  it('si la pestaña A murió (sin latido), la B recupera: 404 y entonces sí lo borra', async () => {
    deOtra(Date.now() - 400_000);
    const ctl = configurar([], { banderas: { venPos: true } }, [conBuscador()]);
    await conSesion(ctl, permisos(...PERMISOS_DE_VENTA));
    const f = TestBed.createComponent(VentaMostrador);
    f.detectChanges();
    ctl.expectOne(`${POS}/turnos/actual`).flush(TURNO_ABIERTO);
    await asentar(f);
    ctl.expectOne(`${VEN}/documentos/doc-ajeno`).flush({}, { status: 404, statusText: 'x' });
    await asentar(f);
    // H8 (DEC-214): el 404 solo no basta; la sonda de la clave lo cierra.
    ctl
      .expectOne((r) => r.url === `${POS}/ventas` && r.method === 'POST' && r.body === null)
      .flush({ codigo: 'core.peticion_mal_formada' }, { status: 400, statusText: 'Bad Request' });
    await asentar(f);
    expect(localStorage.getItem(CLAVE)).toBeNull();
  });

  async function turnoConDiario(ajena: boolean) {
    if (ajena) deOtra(Date.now());
    else
      anotarCobro({
        usuarioId: 'ana',
        tipo: 'venta',
        clave: 'k-1',
        documentoId: 'doc-1',
        pagoIds: ['pg-1'],
      });
    const ctl = configurar([], { banderas: { venPos: true } });
    await conSesion(ctl, permisos(...PERMISOS_DE_CAJA));
    const f = TestBed.createComponent(TurnoActual);
    f.detectChanges();
    ctl.expectOne(`${POS}/turnos/actual`).flush(TURNO_ABIERTO);
    await asentar(f);
    ctl.expectOne((r) => r.url === `${POS}/turnos/t-1/movimientos`).flush(pagina([]));
    await asentar(f);
    return { f, ctl, el: f.nativeElement as HTMLElement };
  }

  it.each([false, true])(
    'no se cierra el turno con un cobro por confirmar (de esta pestaña o de otra: %s)',
    async (ajena) => {
      const m = await turnoConDiario(ajena);
      (m.el.querySelector('[data-corte]') as HTMLButtonElement).click();
      await asentar(m.f);
      expect(m.el.querySelector('[data-corte-bloqueado]')?.textContent).toContain(
        'cobro sin confirmar',
      );
      expect(document.querySelector('app-corte-dialogo')).toBeNull();
      m.ctl.expectNone((r) => r.url.includes('/corte'));
    },
  );

  it('sin cobros por confirmar, el corte abre normal', async () => {
    const ctl = configurar([], { banderas: { venPos: true } });
    await conSesion(ctl, permisos(...PERMISOS_DE_CAJA));
    const f = TestBed.createComponent(TurnoActual);
    f.detectChanges();
    ctl.expectOne(`${POS}/turnos/actual`).flush(TURNO_ABIERTO);
    await asentar(f);
    ctl.expectOne((r) => r.url === `${POS}/turnos/t-1/movimientos`).flush(pagina([]));
    await asentar(f);
    ((f.nativeElement as HTMLElement).querySelector('[data-corte]') as HTMLButtonElement).click();
    await asentar(f);
    expect(document.querySelector('app-corte-dialogo')).not.toBeNull();
  });
});

describe('Sin diario se avisa ANTES de cobrar (IT-033, revisión ciclo 1)', () => {
  afterEach(() => {
    limpiar();
    vi.restoreAllMocks();
  });

  it('con el almacenamiento sin escritura, la pantalla y el diálogo de cobro lo dicen', async () => {
    // La marca de vida de la pestaña (`pestana.*`) se refresca con un temporizador que dejaron pruebas anteriores: no es el
    // diario, y si vence con el almacenamiento lleno deja un error sin atrapar según lo lento de la máquina. Se deja pasar.
    const escribirDeVerdad = Storage.prototype.setItem;
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(function (this: Storage, k, v) {
      if (k.startsWith('pestana.')) return escribirDeVerdad.call(this, k, v);
      throw new DOMException('lleno', 'QuotaExceededError');
    });
    const m = await montar();
    expect(m.el.querySelector('[data-sin-diario]')).not.toBeNull();
    leer(m, 'COD-001');
    await asentar(m.f);
    responderCalculos(m.ctl);
    await asentar(m.f);
    pulsar('F9');
    await asentar(m.f);
    responderFormas(m.ctl);
    await asentar(m.f);
    expect(capa().querySelector('[data-sin-diario]')?.textContent).toContain('no podrás saber');
    void calculoDePrueba;
  });
});

// El dueño de la pestaña vive en la memoria de sesión: cada prueba empieza sin nada guardado.
afterEach(() => sessionStorage.clear());
