import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  componenteDe,
  conSesion,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { elegirOpcion } from '../../pruebas/inv';
import {
  CRM,
  REGISTRAR,
  cambiarConsulta,
  configurarCrm,
  pag,
  permisosCrm,
} from './ayudas-de-prueba';
import { Oportunidades } from './oportunidades';

// IT-432 (PC1; SPEC-CRM-002 §5 a §7; US-CRM-011; BR-CRM-003). Literales copiados del servidor
// (`RutasDeCrm.cs`, `ErroresCrm.cs`, `ReglasDeOportunidades.cs`), no de los tipos de la aplicación (L4). Datos ficticios.
const ADMINISTRAR = 'crm.oportunidad.administrar';
const LISTA = `${CRM}/oportunidades?pagina=1&tamano=50&estado=abierta`;
const FICHA = `${CRM}/oportunidades/o-1`;
const MOTIVOS =
  '/api/v1/core/catalogos/motivos?pagina=1&tamano=200&activo=true&tipo=crm.oportunidad.perdida';
const ETAPAS = `${CRM}/etapas?pagina=1&tamano=100&activa=true`;

const OPORTUNIDAD = {
  id: 'o-1',
  tercero: { id: 't-1', nombre: 'Ana Pérez' },
  titulo: 'Pedido de balatas',
  montoEstimado: 12500.5,
  moneda: 'MXN',
  etapa: { id: 'e-1', nombre: 'Contacto', tipo: 'abierta' },
  probabilidad: 20,
  fechaEsperada: '2026-12-20',
  responsable: { id: 'u-1', nombre: 'Luis Prueba' },
  estado: 'abierta',
  motivoCierreId: null,
  cerradaEn: null,
  relacionado: null,
  creadaPor: { id: 'u-1', nombre: 'Luis Prueba' },
  creadaEn: '2026-12-01T10:00:00-06:00',
  version: 4,
};
const HISTORIAL = [
  {
    versionResultante: 1,
    etapaAnterior: null,
    etapaNueva: { id: 'e-1', nombre: 'Contacto', tipo: 'abierta' },
    momento: '2026-12-01T10:00:00-06:00',
    usuario: { id: 'u-1', nombre: 'Luis Prueba' },
  },
];
const etapa = (id: string, nombre: string, orden: number, tipo = 'abierta', activa = true) => ({
  id,
  nombre,
  orden,
  probabilidadBase: 10 * orden,
  tipo,
  activa,
  version: 1,
});
const ETAPAS_RESP = [
  etapa('e-1', 'Contacto', 1),
  etapa('e-2', 'Cotizada', 2),
  etapa('e-3', 'Ganada', 8, 'ganada'),
];

async function montar(permisos = permisosCrm(ADMINISTRAR), datos: object[] = [OPORTUNIDAD]) {
  const ctl = configurarCrm();
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(Oportunidades);
  f.detectChanges();
  await asentar(f);
  ctl.expectOne(LISTA).flush(pag(datos));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

/** Abre la ficha y responde su lectura con el historial. */
async function abrirFicha(m: Awaited<ReturnType<typeof montar>>, o: object = OPORTUNIDAD) {
  void componenteDe<{ abrir(o: object): Promise<void> }>(m.el).abrir(OPORTUNIDAD);
  await asentar(m.f);
  m.ctl.expectOne(FICHA).flush({ ...o, historial: HISTORIAL });
  await asentar(m.f);
}

const alerta = () => capa().querySelector<HTMLElement>('[role="alertdialog"]');
const accion = (clave: string) => capa().querySelector<HTMLElement>(`[data-${clave}]`);

describe('Aviso «Ir al origen» de una oportunidad (IT-634; AC-CRM-08; SPEC-CRM-002 §6.7)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  const DETALLE = (id: string) => `${CRM}/oportunidades/${id}`;
  const LISTA_ABIERTAS = `${CRM}/oportunidades?pagina=1&tamano=50&estado=abierta`;

  async function montarEn(consulta: Record<string, string>, permisos = permisosCrm(ADMINISTRAR)) {
    const ctl = configurarCrm({}, {}, consulta);
    await conSesion(ctl, permisos);
    const f = TestBed.createComponent(Oportunidades);
    f.detectChanges();
    await asentar(f);
    return { f, ctl, el: f.nativeElement as HTMLElement };
  }

  it('llegar con ?id= abre la ficha de una oportunidad fuera de la primera página', async () => {
    const m = await montarEn({ id: 'o-9' });
    m.ctl.expectOne(LISTA_ABIERTAS).flush(pag([OPORTUNIDAD]));
    m.ctl.expectOne(DETALLE('o-9')).flush({ ...OPORTUNIDAD, id: 'o-9' });
    await asentar(m.f);
    m.ctl.expectOne(DETALLE('o-9')).flush({ ...OPORTUNIDAD, id: 'o-9', historial: HISTORIAL });
    await asentar(m.f);
    expect(capa().querySelector('[data-historial]')).not.toBeNull();
    expect(m.el.querySelector('[data-error-pedido]')).toBeNull();
  });

  it('404 core.no_existe: aviso en la pantalla y ninguna ficha', async () => {
    const m = await montarEn({ id: 'o-404' });
    m.ctl.expectOne(LISTA_ABIERTAS).flush(pag([OPORTUNIDAD]));
    m.ctl
      .expectOne(DETALLE('o-404'))
      .flush({ codigo: 'core.no_existe' }, { status: 404, statusText: 'Not Found' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-pedido]')?.textContent?.trim()).toBeTruthy();
    expect(document.querySelector('[data-historial]')).toBeNull();
  });

  it('sin permiso de embudo no se pide la oportunidad', async () => {
    const m = await montarEn({ id: 'o-9' }, permisosCrm());
    m.ctl.expectNone(DETALLE('o-9'));
  });

  it('ya en la pantalla, un aviso nuevo abre su ficha, y el mismo aviso otra vez también', async () => {
    const m = await montarEn({});
    m.ctl.expectOne(LISTA_ABIERTAS).flush(pag([OPORTUNIDAD]));
    await asentar(m.f);
    const abrirDe = async (id: string) => {
      cambiarConsulta({ id });
      await asentar(m.f);
      m.ctl.expectOne(DETALLE(id)).flush({ ...OPORTUNIDAD, id });
      await asentar(m.f);
      m.ctl.expectOne(DETALLE(id)).flush({ ...OPORTUNIDAD, id, historial: HISTORIAL });
      await asentar(m.f);
    };
    await abrirDe('o-7');
    expect(capa().querySelector('[data-historial]')).not.toBeNull();
    cambiarConsulta({});
    await asentar(m.f);
    await abrirDe('o-7');
    expect(capa().querySelector('[data-historial]')).not.toBeNull();
  });
});

describe('Oportunidades (IT-432; SPEC-CRM-002 §6; US-CRM-011)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista las abiertas con monto y moneda, etapa y estado en texto', async () => {
    const m = await montar();
    const t = m.el.textContent ?? '';
    expect(t).toContain('Pedido de balatas');
    expect(t).toContain('Ana Pérez');
    expect(t).toContain('Contacto');
    expect(t).toContain('12,500.50 MXN');
    expect(t).toContain('20/12/2026');
    expect(t).toContain('Abierta');
  });

  it('vacío: «No hay oportunidades abiertas.»', async () => {
    const m = await montar(permisosCrm(ADMINISTRAR), []);
    expect(m.el.textContent).toContain('No hay oportunidades abiertas.');
  });

  it('error del servidor: aviso con reintento, nunca lista vacía', async () => {
    const ctl = configurarCrm();
    await conSesion(ctl, permisosCrm(ADMINISTRAR));
    const f = TestBed.createComponent(Oportunidades);
    f.detectChanges();
    await asentar(f);
    ctl.expectOne(LISTA).flush({ codigo: 'core.error' }, { status: 500, statusText: 'Error' });
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    expect(el.querySelector('[data-error]')).not.toBeNull();
    expect(el.querySelector('ui-tabla')).toBeNull();
    (el.querySelector('[data-reintentar]') as HTMLElement).click();
    await asentar(f);
    ctl.expectOne(LISTA).flush(pag([OPORTUNIDAD]));
  });

  it('el filtro «Perdidas» pide estado=perdida y «Todas» no manda estado', async () => {
    const m = await montar();
    boton(m.el, 'Perdidas')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${CRM}/oportunidades?pagina=1&tamano=50&estado=perdida`).flush(pag([]));
    await asentar(m.f);
    boton(m.el, 'Todas')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${CRM}/oportunidades?pagina=1&tamano=50`).flush(pag([]));
  });

  it('sin permisos de CRM no hay petición', async () => {
    const ctl = configurarCrm();
    await conSesion(ctl, permisosCrm());
    const f = TestBed.createComponent(Oportunidades);
    f.detectChanges();
    await asentar(f);
    ctl.expectNone(LISTA);
    expect((f.nativeElement as HTMLElement).textContent).toContain(
      'No tienes permiso para ver las oportunidades',
    );
  });

  describe('ficha', () => {
    it('muestra datos e historial, sin axe violaciones', async () => {
      const m = await montar();
      await abrirFicha(m);
      expect(accion('monto')?.textContent).toContain('12,500.50 MXN');
      expect(accion('historial')?.textContent).toContain('Alta → Contacto');
      expect(await violacionesAxe(capa())).toEqual([]);
    });

    it('CP-PC1-03: con solo crm.actividad.registrar no hay acciones de escritura', async () => {
      const m = await montar(permisosCrm(REGISTRAR));
      await abrirFicha(m);
      for (const a of ['avanzar', 'perder', 'ganar']) expect(accion(a)).toBeNull();
    });

    it('una oportunidad cerrada no ofrece acciones (definitiva)', async () => {
      const m = await montar();
      await abrirFicha(m, { ...OPORTUNIDAD, estado: 'ganada' });
      for (const a of ['avanzar', 'perder', 'ganar']) expect(accion(a)).toBeNull();
    });

    it('CP-PC1-01: avanzar ofrece solo etapas abiertas distintas de la actual y manda etapaId y version', async () => {
      const m = await montar();
      await abrirFicha(m);
      accion('avanzar')?.click();
      await asentar(m.f);
      m.ctl.expectOne(ETAPAS).flush(pag(ETAPAS_RESP));
      await asentar(m.f);
      // Sin elegir etapa no sale nada.
      boton(capa(), 'Avanzar')?.click();
      await asentar(m.f);
      expect(capa().textContent).toContain('Elija la etapa a la que avanza.');
      await elegirOpcion(() => asentar(m.f), capa(), 'Etapa nueva', 'Cotizada');
      escribir(campoPorEtiqueta(capa(), 'Probabilidad'), '60');
      const enviar = Array.from(
        capa().querySelectorAll<HTMLButtonElement>('button[type=submit]'),
      ).at(-1);
      enviar?.click();
      await asentar(m.f);
      const r = m.ctl.expectOne(`${FICHA}/avanzar`);
      expect(r.request.method).toBe('POST');
      expect(r.request.body).toEqual({ etapaId: 'e-2', probabilidad: 60, version: 4 });
      expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
      r.flush({ ...OPORTUNIDAD, version: 5 });
      await asentar(m.f);
      m.ctl.expectOne(LISTA).flush(pag([OPORTUNIDAD]));
    });

    it('avanzar: una probabilidad fuera de 0 a 100 no sale', async () => {
      const m = await montar();
      await abrirFicha(m);
      accion('avanzar')?.click();
      await asentar(m.f);
      m.ctl.expectOne(ETAPAS).flush(pag(ETAPAS_RESP));
      await asentar(m.f);
      await elegirOpcion(() => asentar(m.f), capa(), 'Etapa nueva', 'Cotizada');
      escribir(campoPorEtiqueta(capa(), 'Probabilidad'), '101');
      (
        Array.from(capa().querySelectorAll<HTMLButtonElement>('button[type=submit]')).at(
          -1,
        ) as HTMLElement
      ).click();
      await asentar(m.f);
      m.ctl.expectNone(`${FICHA}/avanzar`);
      expect(capa().textContent).toContain('Escriba un entero de 0 a 100.');
    });

    it('409 de versión al avanzar: relee, avisa y no reenvía', async () => {
      const m = await montar();
      await abrirFicha(m);
      accion('avanzar')?.click();
      await asentar(m.f);
      m.ctl.expectOne(ETAPAS).flush(pag(ETAPAS_RESP));
      await asentar(m.f);
      await elegirOpcion(() => asentar(m.f), capa(), 'Etapa nueva', 'Cotizada');
      (
        Array.from(capa().querySelectorAll<HTMLButtonElement>('button[type=submit]')).at(
          -1,
        ) as HTMLElement
      ).click();
      await asentar(m.f);
      m.ctl
        .expectOne(`${FICHA}/avanzar`)
        .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'Conflict' });
      await asentar(m.f);
      m.ctl.expectOne(FICHA).flush({
        ...OPORTUNIDAD,
        etapa: { id: 'e-2', nombre: 'Cotizada', tipo: 'abierta' },
        version: 5,
      });
      await asentar(m.f);
      expect(capa().querySelector('[data-cambios]')).not.toBeNull();
      expect(accion('etapa')?.textContent).toContain('Cotizada');
      m.ctl.expectNone(`${FICHA}/avanzar`);
    });

    it('BR-CRM-004: ganar pide confirmación y manda solo version, sin crear venta', async () => {
      const m = await montar();
      await abrirFicha(m);
      accion('ganar')?.click();
      await asentar(m.f);
      m.ctl.expectNone(`${FICHA}/ganar`);
      boton(alerta() as HTMLElement, 'Ganar')?.click();
      await asentar(m.f);
      const r = m.ctl.expectOne(`${FICHA}/ganar`);
      expect(r.request.method).toBe('POST');
      expect(r.request.body).toEqual({ version: 4 });
      expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
      r.flush({ ...OPORTUNIDAD, estado: 'ganada', version: 5 });
      await asentar(m.f);
      m.ctl.expectOne(LISTA).flush(pag([]));
    });

    it('AC-CRM-05 / BR-CRM-003: perder sin motivo no sale; con motivo, cuerpo exacto', async () => {
      const m = await montar();
      await abrirFicha(m);
      accion('perder')?.click();
      await asentar(m.f);
      m.ctl.expectOne(MOTIVOS).flush(
        pag([
          {
            id: 'm-1',
            clave: 'precio',
            descripcion: 'Precio',
            tipo: 'crm.oportunidad.perdida',
            activo: true,
          },
          {
            id: 'm-2',
            clave: 'otro',
            descripcion: 'Ajeno',
            tipo: 'ven.cotizacion.perdida',
            activo: true,
          },
        ]),
      );
      await asentar(m.f);
      const enviar = () =>
        (
          Array.from(capa().querySelectorAll<HTMLButtonElement>('button[type=submit]')).at(
            -1,
          ) as HTMLElement
        ).click();
      enviar();
      await asentar(m.f);
      m.ctl.expectNone(`${FICHA}/perder`);
      expect(capa().textContent).toContain('Elija el motivo de la pérdida.');
      expect(capa().textContent).not.toContain('Ajeno');
      await elegirOpcion(() => asentar(m.f), capa(), 'Motivo de la pérdida', 'Precio');
      enviar();
      await asentar(m.f);
      const r = m.ctl.expectOne(`${FICHA}/perder`);
      expect(r.request.method).toBe('POST');
      expect(r.request.body).toEqual({ motivoId: 'm-1', version: 4 });
      expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
      r.flush({ ...OPORTUNIDAD, estado: 'perdida', motivoCierreId: 'm-1', version: 5 });
      await asentar(m.f);
      m.ctl.expectOne(LISTA).flush(pag([]));
    });

    it('sin motivos configurados no se inventa ninguno: avisa y no hay con qué perder', async () => {
      const m = await montar();
      await abrirFicha(m);
      accion('perder')?.click();
      await asentar(m.f);
      m.ctl.expectOne(MOTIVOS).flush(pag([]));
      await asentar(m.f);
      expect(capa().querySelector('[data-sin-motivos]')).not.toBeNull();
    });

    it('409 transicion_invalida al perder: se muestra el error y se relee lo vigente', async () => {
      const m = await montar();
      await abrirFicha(m);
      accion('perder')?.click();
      await asentar(m.f);
      m.ctl.expectOne(MOTIVOS).flush(
        pag([
          {
            id: 'm-1',
            clave: 'precio',
            descripcion: 'Precio',
            tipo: 'crm.oportunidad.perdida',
            activo: true,
          },
        ]),
      );
      await asentar(m.f);
      await elegirOpcion(() => asentar(m.f), capa(), 'Motivo de la pérdida', 'Precio');
      (
        Array.from(capa().querySelectorAll<HTMLButtonElement>('button[type=submit]')).at(
          -1,
        ) as HTMLElement
      ).click();
      await asentar(m.f);
      m.ctl
        .expectOne(`${FICHA}/perder`)
        .flush(
          { codigo: 'crm.oportunidad.transicion_invalida' },
          { status: 409, statusText: 'Conflict' },
        );
      await asentar(m.f);
      m.ctl.expectOne(FICHA).flush({ ...OPORTUNIDAD, estado: 'ganada', version: 5 });
      await asentar(m.f);
      expect(capa().querySelector('[data-error]')?.textContent).toContain('ya está cerrada');
      expect(accion('perder')).toBeNull();
    });

    it('respuesta perdida al ganar: se repite con la misma clave', async () => {
      const m = await montar();
      await abrirFicha(m);
      accion('ganar')?.click();
      await asentar(m.f);
      boton(alerta() as HTMLElement, 'Ganar')?.click();
      await asentar(m.f);
      const primero = m.ctl.expectOne(`${FICHA}/ganar`);
      const clave = primero.request.headers.get('Idempotency-Key');
      primero.error(new ProgressEvent('error'), { status: 0 });
      await asentar(m.f);
      expect(capa().querySelector('[data-por-confirmar]')).not.toBeNull();
      boton(capa(), 'Repetir el envío')?.click();
      await asentar(m.f);
      const segundo = m.ctl.expectOne(`${FICHA}/ganar`);
      expect(segundo.request.headers.get('Idempotency-Key')).toBe(clave);
      expect(segundo.request.body).toEqual({ version: 4 });
      segundo.flush({ ...OPORTUNIDAD, estado: 'ganada', version: 5 });
      await asentar(m.f);
      m.ctl.expectOne(LISTA).flush(pag([]));
    });

    // ---- IT-434: corregir y ganar con cotización (`PUT /oportunidades/{id}`, `PeticionDeGanar.Relacionado`) ----
    const enviarUltimo = () =>
      (
        Array.from(capa().querySelectorAll<HTMLButtonElement>('button[type=submit]')).at(
          -1,
        ) as HTMLElement
      ).click();

    it('AC-434-05: corregir manda solo lo que cambió y version; vaciar la fecha va como null', async () => {
      const m = await montar();
      await abrirFicha(m);
      accion('corregir')?.click();
      await asentar(m.f);
      expect((campoPorEtiqueta(capa(), 'Título') as HTMLInputElement).value).toBe(
        'Pedido de balatas',
      );
      escribir(campoPorEtiqueta(capa(), 'Monto estimado'), '13000.00');
      escribir(campoPorEtiqueta(capa(), 'Fecha esperada'), '');
      enviarUltimo();
      await asentar(m.f);
      const r = m.ctl.expectOne(FICHA);
      expect(r.request.method).toBe('PUT');
      expect(r.request.body).toEqual({ montoEstimado: 13000, fechaEsperada: null, version: 4 });
      expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
      r.flush({ ...OPORTUNIDAD, montoEstimado: 13000, fechaEsperada: null, version: 5 });
      await asentar(m.f);
      m.ctl.expectOne(LISTA).flush(pag([OPORTUNIDAD]));
    });

    it('AC-434-05: sin cambios o con datos inválidos no se envía', async () => {
      const m = await montar();
      await abrirFicha(m);
      accion('corregir')?.click();
      await asentar(m.f);
      enviarUltimo();
      await asentar(m.f);
      m.ctl.expectNone(FICHA);
      expect(capa().querySelector('[data-sin-cambios]')).not.toBeNull();
      escribir(campoPorEtiqueta(capa(), 'Monto estimado'), '1,5');
      escribir(campoPorEtiqueta(capa(), 'Moneda'), 'mx');
      enviarUltimo();
      await asentar(m.f);
      m.ctl.expectNone(FICHA);
      expect(capa().textContent).toContain('Escriba un número con punto decimal');
      expect(capa().textContent).toContain('Escriba tres letras mayúsculas');
    });

    it('AC-434-06: 409 de versión al corregir relee, avisa y no reenvía', async () => {
      const m = await montar();
      await abrirFicha(m);
      accion('corregir')?.click();
      await asentar(m.f);
      escribir(campoPorEtiqueta(capa(), 'Título'), 'Otro título');
      enviarUltimo();
      await asentar(m.f);
      m.ctl
        .expectOne(FICHA)
        .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'Conflict' });
      await asentar(m.f);
      m.ctl.expectOne(FICHA).flush({ ...OPORTUNIDAD, titulo: 'De otra persona', version: 5 });
      await asentar(m.f);
      expect(capa().querySelector('[data-cambios]')).not.toBeNull();
      expect(capa().querySelector('[data-titulo]')?.textContent).toContain('De otra persona');
      m.ctl.expectNone(FICHA);
    });

    it('CP-PC1-03 (IT-434): con solo crm.actividad.registrar no hay corregir ni ganar con cotización', async () => {
      const m = await montar(permisosCrm(REGISTRAR));
      await abrirFicha(m);
      expect(accion('corregir')).toBeNull();
      expect(accion('ganar-con-cotizacion')).toBeNull();
    });

    it('AC-434-07: ganar con cotización manda relacionado {tipo, id} y version; sin id válido no sale', async () => {
      const m = await montar();
      await abrirFicha(m);
      accion('ganar-con-cotizacion')?.click();
      await asentar(m.f);
      enviarUltimo();
      await asentar(m.f);
      m.ctl.expectNone(`${FICHA}/ganar`);
      expect(capa().textContent).toContain('Escriba el identificador de la cotización');
      escribir(
        campoPorEtiqueta(capa(), 'Identificador de la cotización'),
        '3f2504e0-4f89-11d3-9a0c-0305e82c3301',
      );
      enviarUltimo();
      await asentar(m.f);
      const r = m.ctl.expectOne(`${FICHA}/ganar`);
      expect(r.request.body).toEqual({
        relacionado: { tipo: 'ven.cotizacion', id: '3f2504e0-4f89-11d3-9a0c-0305e82c3301' },
        version: 4,
      });
      expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
      r.flush({ ...OPORTUNIDAD, estado: 'ganada', version: 5 });
      await asentar(m.f);
      m.ctl.expectOne(LISTA).flush(pag([]));
    });

    it('AC-434-07: 422 relacionado_no_valido se muestra y la oportunidad sigue abierta', async () => {
      const m = await montar();
      await abrirFicha(m);
      accion('ganar-con-cotizacion')?.click();
      await asentar(m.f);
      escribir(
        campoPorEtiqueta(capa(), 'Identificador de la cotización'),
        '3f2504e0-4f89-11d3-9a0c-0305e82c3301',
      );
      enviarUltimo();
      await asentar(m.f);
      m.ctl
        .expectOne(`${FICHA}/ganar`)
        .flush(
          { codigo: 'crm.relacionado.no_valido' },
          { status: 422, statusText: 'Unprocessable' },
        );
      await asentar(m.f);
      expect(capa().querySelector('[data-error]')?.textContent).toContain(
        'El documento relacionado no es válido.',
      );
      m.ctl.expectNone(LISTA);
    });
  });
});
