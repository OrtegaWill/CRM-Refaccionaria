import { TestBed } from '@angular/core/testing';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { type PosServicio, anotarCobro, cobrosPendientesDe } from '@nucleo/pos';
import type { VentasServicio } from '@nucleo/ventas';
import { ControladorDeCobro } from './cobro';
import { EnvioSinRespuesta } from './envio-sin-respuesta';

type Anotada = Parameters<typeof anotarCobro>[0];

const sinRed = () =>
  Promise.resolve({
    ok: false as const,
    error: { clase: 'servidor' as const, mensaje: '', recargar: false },
  });

describe('IT-284: el aviso «anterior sin confirmar» dice qué era (SPEC-POS-001 §5.1)', () => {
  afterEach(() => localStorage.clear());

  const CASOS: readonly [string, Anotada['tipo'], Anotada['ruta'], string, string][] = [
    ['venta', 'venta', 'venta', 'Un cobro anterior sin confirmar', 'cobrar esa misma venta'],
    [
      'pendiente',
      'pendiente',
      'documento',
      'Una venta pendiente de cobro anterior sin confirmar',
      'dejar pendiente esa misma venta',
    ],
    [
      'crédito',
      'credito',
      'documento',
      'Una venta a crédito anterior sin confirmar',
      'vender a crédito esa misma venta',
    ],
    [
      'cobro de un documento',
      'documento',
      'cobro',
      'Un cobro anterior sin confirmar',
      'cobrar ese mismo documento',
    ],
    ['abono', 'abono', 'cobro', 'Un abono anterior sin confirmar', 'cobrar ese abono'],
    [
      'reversa',
      'documento',
      'reembolso',
      'Una reversa de abono anterior sin confirmar',
      'revertir ese mismo abono',
    ],
    [
      'ruta desconocida',
      'documento',
      undefined,
      'Una operación de caja anterior sin confirmar',
      'repetir esa operación',
    ],
    ['anticipo', 'anticipo', 'cobro', 'Un anticipo anterior sin confirmar', 'recibir ese anticipo'],
  ];

  it.each(CASOS)('%s', async (_nombre, tipo, ruta, titulo, noRepetir) => {
    const documentoId = uuidV7();
    anotarCobro({
      usuarioId: 'ana',
      tipo,
      clave: 'k-284',
      documentoId,
      pagoIds: tipo === 'pendiente' || tipo === 'credito' ? [] : ['pg-284'],
      ...(ruta ? { ruta } : {}),
    });
    const controlador = new ControladorDeCobro(
      { consultarPago: sinRed } as unknown as PosServicio,
      { obtenerDocumento: sinRed } as unknown as VentasServicio,
      () => 'ana',
    );
    await controlador.recuperar(cobrosPendientesDe('ana')[0]);
    const f = TestBed.createComponent(EnvioSinRespuesta);
    f.componentRef.setInput('controlador', controlador);
    f.detectChanges();
    const el = f.nativeElement as HTMLElement;
    const texto = (el.querySelector('[data-sin-confirmar]')?.textContent ?? '').replace(
      /\s+/g,
      ' ',
    );
    expect(texto).toContain(titulo);
    expect(texto).toContain(`No vuelvas a ${noRepetir} hasta saberlo.`);
    controlador.descartar();
  });
});
