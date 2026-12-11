using System.Runtime.InteropServices;

namespace SpotifyGestures;

internal sealed unsafe class NeuralModel : IDisposable
{
    private const string Library = "libneuralnetworks.so";
    [StructLayout(LayoutKind.Sequential)]
    private struct Operand { public int Type; public uint Rank; public int* Dimensions; public float Scale; public int Zero; }
    [DllImport(Library)] private static extern int ANeuralNetworksModel_create(out nint model);
    [DllImport(Library)] private static extern int ANeuralNetworksModel_addOperand(nint model, ref Operand operand);
    [DllImport(Library)] private static extern int ANeuralNetworksModel_setOperandValue(nint model, int index, nint buffer, nuint size);
    [DllImport(Library)] private static extern int ANeuralNetworksModel_addOperation(nint model, int type, uint inputCount, int* inputs, uint outputCount, int* outputs);
    [DllImport(Library)] private static extern int ANeuralNetworksModel_identifyInputsAndOutputs(nint model, uint inputCount, int* inputs, uint outputCount, int* outputs);
    [DllImport(Library)] private static extern int ANeuralNetworksModel_finish(nint model);
    [DllImport(Library)] private static extern void ANeuralNetworksModel_free(nint model);
    [DllImport(Library)] private static extern int ANeuralNetworksCompilation_create(nint model, out nint compilation);
    [DllImport(Library)] private static extern int ANeuralNetworksCompilation_setPreference(nint compilation, int preference);
    [DllImport(Library)] private static extern int ANeuralNetworksCompilation_finish(nint compilation);
    [DllImport(Library)] private static extern void ANeuralNetworksCompilation_free(nint compilation);
    [DllImport(Library)] private static extern int ANeuralNetworksExecution_create(nint compilation, out nint execution);
    [DllImport(Library)] private static extern int ANeuralNetworksExecution_setInput(nint execution, int index, nint type, nint buffer, nuint size);
    [DllImport(Library)] private static extern int ANeuralNetworksExecution_setOutput(nint execution, int index, nint type, nint buffer, nuint size);
    [DllImport(Library)] private static extern int ANeuralNetworksExecution_compute(nint execution);
    [DllImport(Library)] private static extern void ANeuralNetworksExecution_free(nint execution);

    private nint model, compilation;
    private readonly List<GCHandle> handles = [];
    public float[] Input { get; private set; } = [];
    public float[][] Outputs { get; private set; } = [];
    private nint inputAddress;
    private nint[] outputAddresses = [];
    private nint Pin(Array value) {
        var handle = GCHandle.Alloc(value, GCHandleType.Pinned);
        handles.Add(handle);
        return handle.AddrOfPinnedObject();
    }
    private static void Check(int code, string step) {
        if (code != 0) throw new InvalidOperationException($"Błąd modelu dłoni ({step}, kod {code}).");
    }
    private static int[] Ints(BinaryReader r) {
        var values = new int[r.ReadInt32()];
        for (int i=0; i<values.Length; i++) values[i]=r.ReadInt32();
        return values;
    }
    public NeuralModel(Stream stream) {
        try {
            using var r = new BinaryReader(stream);
            if (r.ReadUInt32() != 0x314e4e47) throw new InvalidDataException();
            Check(ANeuralNetworksModel_create(out model), "model");
            var sizes = new int[r.ReadInt32()];
            for (int i=0; i<sizes.Length; i++) {
                int type=r.ReadInt32(); int[] shape=Ints(r);
                sizes[i]=shape.Aggregate(1,(a,b)=>a*b);
                fixed (int* dims=shape) {
                    var operand=new Operand { Type=type, Rank=(uint)shape.Length, Dimensions=dims };
                    Check(ANeuralNetworksModel_addOperand(model,ref operand),"tensor");
                }
                int length=r.ReadInt32();
                if (length>0) {
                    var data=r.ReadBytes(length);
                    if (data.Length!=length) throw new EndOfStreamException();
                    Check(ANeuralNetworksModel_setOperandValue(model,i,Pin(data),(nuint)length),"wagi");
                }
            }
            int count=r.ReadInt32();
            for (int i=0; i<count; i++) {
                int type=r.ReadInt32();int[] inputs=Ints(r),outputs=Ints(r);
                fixed (int* a=inputs,b=outputs)
                    Check(ANeuralNetworksModel_addOperation(model,type,(uint)inputs.Length,a,(uint)outputs.Length,b),$"operacja {type}");
            }
            int[] ins=Ints(r),outs=Ints(r);
            fixed (int* a=ins,b=outs)
                Check(ANeuralNetworksModel_identifyInputsAndOutputs(model,(uint)ins.Length,a,(uint)outs.Length,b),"wyjścia");
            Check(ANeuralNetworksModel_finish(model),"graf");
            Check(ANeuralNetworksCompilation_create(model,out compilation),"kompilacja");
            Check(ANeuralNetworksCompilation_setPreference(compilation,2),"wydajność");
            Check(ANeuralNetworksCompilation_finish(compilation),"przygotowanie");
            Input=new float[sizes[ins.Single()]];inputAddress=Pin(Input);
            Outputs=outs.Select(i=>new float[sizes[i]]).ToArray();
            outputAddresses=Outputs.Select(value=>Pin(value)).ToArray();
        } catch { Dispose(); throw; }
    }
    public void Run() {
        Check(ANeuralNetworksExecution_create(compilation,out var exec),"start");
        try {
            Check(ANeuralNetworksExecution_setInput(exec,0,0,inputAddress,(nuint)(4*Input.Length)),"obraz");
            for (int i=0;i<Outputs.Length;i++)
                Check(ANeuralNetworksExecution_setOutput(exec,i,0,outputAddresses[i],(nuint)(4*Outputs[i].Length)),"wynik");
            Check(ANeuralNetworksExecution_compute(exec),"analiza");
        } finally { ANeuralNetworksExecution_free(exec); }
    }
    public void Dispose() {
        if (compilation!=0) { ANeuralNetworksCompilation_free(compilation); compilation=0; }
        if (model!=0) { ANeuralNetworksModel_free(model); model=0; }
        foreach (var handle in handles) handle.Free();
        handles.Clear();
    }
}
