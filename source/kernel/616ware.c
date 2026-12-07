// 616ware.sys - kernel read/write bridge for 616WARE.
//
// The user-mode reader opens the game with PROCESS_VM_READ. Anything that strips handles or
// blocks OpenProcess kills it. This driver keeps a referenced EPROCESS for the target and does
// the copy with MmCopyVirtualMemory, which never opens a handle in the target at all.
//
// Build:  see build.ps1 (needs the WDK). Load: sc create 616ware type= kernel binPath= <path>
//         then sc start 616ware. Unsigned images need test signing or DSE off.

#include <ntifs.h>   // PsLookupProcessByProcessId, EPROCESS

// The 22621 km headers do not declare MmCopyVirtualMemory even though ntoskrnl exports it.
// Declaring it here is the documented prototype from wdm.h's NTDDI_WIN8 block.
NTKERNELAPI
NTSTATUS
NTAPI
MmCopyVirtualMemory(
    _In_ PEPROCESS SourceProcess,
    _In_ PVOID SourceAddress,
    _In_ PEPROCESS TargetProcess,
    _Out_ PVOID TargetAddress,
    _In_ SIZE_T BufferSize,
    _In_ KPROCESSOR_MODE PreviousMode,
    _Out_ PSIZE_T ReturnSize
    );

#define DEVICE_NAME  L"\\Device\\616ware"
#define SYMLINK_NAME L"\\DosDevices\\616ware"

#define IOCTL_SET_PID CTL_CODE(FILE_DEVICE_UNKNOWN, 0x800, METHOD_BUFFERED, FILE_ANY_ACCESS)
#define IOCTL_READ    CTL_CODE(FILE_DEVICE_UNKNOWN, 0x801, METHOD_BUFFERED, FILE_ANY_ACCESS)
#define IOCTL_WRITE   CTL_CODE(FILE_DEVICE_UNKNOWN, 0x802, METHOD_BUFFERED, FILE_ANY_ACCESS)
#define IOCTL_BASE    CTL_CODE(FILE_DEVICE_UNKNOWN, 0x803, METHOD_BUFFERED, FILE_ANY_ACCESS)

#define MAX_XFER 0x10000
#define RW_HEADER FIELD_OFFSET(RW_REQUEST, Data)

typedef struct _RW_REQUEST {
    ULONG64 Address;
    ULONG   Size;
    ULONG   Pid;
    UCHAR   Data[1];
} RW_REQUEST, *PRW_REQUEST;

static PEPROCESS g_Target = NULL;
static ULONG     g_TargetPid = 0;

static NTSTATUS CopyToTarget(ULONG64 address, PVOID buffer, ULONG size)
{
    PEPROCESS target;
    NTSTATUS status;
    SIZE_T copied = 0;

    if (address < 0x10000 || size == 0 || size > MAX_XFER) return STATUS_INVALID_PARAMETER;

    target = (PEPROCESS)InterlockedCompareExchangePointer((PVOID volatile*)&g_Target, NULL, NULL);
    if (target == NULL) return STATUS_PORT_DISCONNECTED;

    status = MmCopyVirtualMemory(PsGetCurrentProcess(), buffer, target, (PVOID)(ULONG_PTR)address,
                                 size, KernelMode, &copied);
    if (NT_SUCCESS(status) && copied != size) status = STATUS_PARTIAL_COPY;
    return status;
}

static NTSTATUS CopyFromTarget(ULONG64 address, PVOID buffer, ULONG size)
{
    PEPROCESS target;
    NTSTATUS status;
    SIZE_T copied = 0;

    if (address < 0x10000 || size == 0 || size > MAX_XFER) return STATUS_INVALID_PARAMETER;

    target = (PEPROCESS)InterlockedCompareExchangePointer((PVOID volatile*)&g_Target, NULL, NULL);
    if (target == NULL) return STATUS_PORT_DISCONNECTED;

    status = MmCopyVirtualMemory(target, (PVOID)(ULONG_PTR)address, PsGetCurrentProcess(), buffer,
                                 size, KernelMode, &copied);
    if (NT_SUCCESS(status) && copied != size) status = STATUS_PARTIAL_COPY;
    return status;
}

static NTSTATUS SetTarget(ULONG pid)
{
    PEPROCESS next = NULL;
    PEPROCESS old;
    NTSTATUS status;

    if (pid == 0) {
        old = (PEPROCESS)InterlockedExchangePointer((PVOID volatile*)&g_Target, NULL);
        g_TargetPid = 0;
        if (old) ObDereferenceObject(old);
        return STATUS_SUCCESS;
    }

    status = PsLookupProcessByProcessId((HANDLE)(ULONG_PTR)pid, &next);
    if (!NT_SUCCESS(status)) return status;

    old = (PEPROCESS)InterlockedExchangePointer((PVOID volatile*)&g_Target, next);
    g_TargetPid = pid;
    if (old) ObDereferenceObject(old);
    return STATUS_SUCCESS;
}

static NTSTATUS DeviceControl(PDEVICE_OBJECT device, PIRP irp)
{
    PIO_STACK_LOCATION stack = IoGetCurrentIrpStackLocation(irp);
    ULONG code = stack->Parameters.DeviceIoControl.IoControlCode;
    ULONG inLen = stack->Parameters.DeviceIoControl.InputBufferLength;
    ULONG outLen = stack->Parameters.DeviceIoControl.OutputBufferLength;
    PVOID buffer = irp->AssociatedIrp.SystemBuffer;
    NTSTATUS status = STATUS_INVALID_DEVICE_REQUEST;
    ULONG written = 0;

    UNREFERENCED_PARAMETER(device);

    switch (code) {
    case IOCTL_SET_PID:
        if (inLen >= sizeof(ULONG)) {
            status = SetTarget(*(ULONG*)buffer);
            if (NT_SUCCESS(status)) {
                *(ULONG*)buffer = g_TargetPid;
                written = sizeof(ULONG);
            }
        } else {
            status = STATUS_BUFFER_TOO_SMALL;
        }
        break;

    case IOCTL_READ:
        if (inLen >= (ULONG)RW_HEADER) {
            PRW_REQUEST request = (PRW_REQUEST)buffer;
            if (request->Size > MAX_XFER) { status = STATUS_INVALID_PARAMETER; break; }
            if (outLen < request->Size) { status = STATUS_BUFFER_TOO_SMALL; break; }
            status = CopyFromTarget(request->Address, buffer, request->Size);
            if (NT_SUCCESS(status)) written = request->Size;
        } else {
            status = STATUS_BUFFER_TOO_SMALL;
        }
        break;

    case IOCTL_WRITE:
        if (inLen >= (ULONG)RW_HEADER) {
            PRW_REQUEST request = (PRW_REQUEST)buffer;
            if (request->Size > MAX_XFER) { status = STATUS_INVALID_PARAMETER; break; }
            if (inLen < (ULONG)RW_HEADER + request->Size) { status = STATUS_BUFFER_TOO_SMALL; break; }
            status = CopyToTarget(request->Address, request->Data, request->Size);
            if (NT_SUCCESS(status)) written = request->Size;
        } else {
            status = STATUS_BUFFER_TOO_SMALL;
        }
        break;

    case IOCTL_BASE:
        // The client already has the main module base from Process.MainModule. Reading the PEB
        // from here would mean relying on _PEB offsets that move between builds, so the ioctl
        // exists to say "not supported" rather than to guess.
        status = STATUS_NOT_SUPPORTED;
        break;

    default:
        break;
    }

    irp->IoStatus.Status = status;
    irp->IoStatus.Information = written;
    IoCompleteRequest(irp, IO_NO_INCREMENT);
    return status;
}

static NTSTATUS CreateClose(PDEVICE_OBJECT device, PIRP irp)
{
    UNREFERENCED_PARAMETER(device);
    irp->IoStatus.Status = STATUS_SUCCESS;
    irp->IoStatus.Information = 0;
    IoCompleteRequest(irp, IO_NO_INCREMENT);
    return STATUS_SUCCESS;
}

static VOID Unload(PDRIVER_OBJECT driver)
{
    UNICODE_STRING link;
    SetTarget(0);
    RtlInitUnicodeString(&link, SYMLINK_NAME);
    IoDeleteSymbolicLink(&link);
    if (driver->DeviceObject) IoDeleteDevice(driver->DeviceObject);
}

NTSTATUS DriverEntry(PDRIVER_OBJECT driver, PUNICODE_STRING registry)
{
    UNICODE_STRING name, link;
    PDEVICE_OBJECT device = NULL;
    NTSTATUS status;

    UNREFERENCED_PARAMETER(registry);

    RtlInitUnicodeString(&name, DEVICE_NAME);
    status = IoCreateDevice(driver, 0, &name, FILE_DEVICE_UNKNOWN, FILE_DEVICE_SECURE_OPEN,
                            FALSE, &device);
    if (!NT_SUCCESS(status)) return status;

    RtlInitUnicodeString(&link, SYMLINK_NAME);
    status = IoCreateSymbolicLink(&link, &name);
    if (!NT_SUCCESS(status)) {
        IoDeleteDevice(device);
        return status;
    }

    driver->MajorFunction[IRP_MJ_CREATE] = CreateClose;
    driver->MajorFunction[IRP_MJ_CLOSE] = CreateClose;
    driver->MajorFunction[IRP_MJ_DEVICE_CONTROL] = DeviceControl;
    driver->DriverUnload = Unload;
    return STATUS_SUCCESS;
}
