using ServiceFlow.Application.Operations;
using ServiceFlow.Domain.Operations;
using Xunit;

namespace ServiceFlow.UnitTests.Operations;

/// <summary>
/// M2 §12.3 pair matrix: every allowed (ServiceRequest, WorkOrder) pair is
/// accepted and every other pair is rejected before commit.
/// </summary>
public sealed class StatusPairMatrixTests
{
    private static readonly ServiceRequestStatus[] AllRequestStatuses = Enum.GetValues<ServiceRequestStatus>();
    private static readonly WorkOrderStatus[] AllWorkOrderStatuses = Enum.GetValues<WorkOrderStatus>();

    [Fact]
    public void Matrix_matches_M2_12_3_for_every_status_combination()
    {
        var failures = new List<string>();
        var allowed = 0;

        foreach (var requestStatus in AllRequestStatuses)
        {
            foreach (var workOrderStatus in AllWorkOrderStatuses)
            {
                // WAITING_PARTS depends on actual_start (M2 §12.3), so both values are checked.
                foreach (var started in new[] { false, true })
                {
                    var expected = IsAllowed(requestStatus, workOrderStatus, started);
                    var (request, order) = CreatePair(requestStatus, workOrderStatus, started);
                    var actual = OperationsService.IsStatusPairAllowed(request, order);

                    if (expected != actual)
                    {
                        failures.Add($"{requestStatus} / {workOrderStatus} (started={started}): expected {expected}, got {actual}");
                    }

                    if (actual)
                    {
                        allowed++;
                    }
                }
            }
        }

        Assert.Empty(failures);
        Assert.True(allowed > 0);
    }

    [Fact]
    public void WaitingParts_pair_depends_on_started_at()
    {
        var (requestStarted, orderStarted) = CreatePair(ServiceRequestStatus.WaitingParts, WorkOrderStatus.WaitingParts, started: true);
        var (requestNotStarted, orderNotStarted) = CreatePair(ServiceRequestStatus.WaitingParts, WorkOrderStatus.WaitingParts, started: false);

        Assert.True(OperationsService.IsStatusPairAllowed(requestStarted, orderStarted));
        Assert.False(OperationsService.IsStatusPairAllowed(requestNotStarted, orderNotStarted));
    }

    [Fact]
    public void Accepted_request_rejects_waiting_parts_after_start()
    {
        var (request, order) = CreatePair(ServiceRequestStatus.Accepted, WorkOrderStatus.WaitingParts, started: true);
        Assert.False(OperationsService.IsStatusPairAllowed(request, order));
    }

    private static bool IsAllowed(ServiceRequestStatus requestStatus, WorkOrderStatus workOrderStatus, bool started) =>
        workOrderStatus switch
        {
            WorkOrderStatus.Delivered => requestStatus is ServiceRequestStatus.Resolved or ServiceRequestStatus.Closed,
            WorkOrderStatus.Cancelled or WorkOrderStatus.Rejected => requestStatus is
                ServiceRequestStatus.New or
                ServiceRequestStatus.Triaged or
                ServiceRequestStatus.Rejected or
                ServiceRequestStatus.Closed,
            _ => requestStatus switch
            {
                ServiceRequestStatus.Accepted => workOrderStatus is
                    WorkOrderStatus.Draft or
                    WorkOrderStatus.Diagnosis or
                    WorkOrderStatus.Approved or
                    WorkOrderStatus.Scheduled ||
                    (workOrderStatus == WorkOrderStatus.WaitingParts && !started),
                ServiceRequestStatus.WaitingCustomer => workOrderStatus is
                    WorkOrderStatus.AwaitingApproval or
                    WorkOrderStatus.InProgress,
                ServiceRequestStatus.InProgress => workOrderStatus is
                    WorkOrderStatus.InProgress or
                    WorkOrderStatus.WaitingParts or
                    WorkOrderStatus.Rework or
                    WorkOrderStatus.QualityCheck,
                ServiceRequestStatus.WaitingParts => workOrderStatus == WorkOrderStatus.WaitingParts && started,
                ServiceRequestStatus.Resolved => workOrderStatus is WorkOrderStatus.Completed or WorkOrderStatus.Delivered,
                _ => false
            }
        };

    private static (ServiceRequest Request, WorkOrder Order) CreatePair(
        ServiceRequestStatus requestStatus,
        WorkOrderStatus workOrderStatus,
        bool started)
    {
        var request = ServiceRequest.Create(
            "SR-MATRIX",
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "matrix",
            ServicePriority.Normal,
            Guid.NewGuid());
        RequestTransitions[requestStatus](request);

        var order = WorkOrder.Create("WO-MATRIX", request.CustomerId);
        OrderTransitions[workOrderStatus](order, started);
        return (request, order);
    }

    private static readonly Dictionary<ServiceRequestStatus, Action<ServiceRequest>> RequestTransitions = new()
    {
        [ServiceRequestStatus.New] = _ => { },
        [ServiceRequestStatus.Triaged] = request => request.Triage(Guid.NewGuid()),
        [ServiceRequestStatus.Rejected] = request =>
        {
            request.Triage(Guid.NewGuid());
            request.Reject();
        },
        [ServiceRequestStatus.Accepted] = request =>
        {
            request.Triage(Guid.NewGuid());
            request.Accept();
        },
        [ServiceRequestStatus.WaitingCustomer] = request =>
        {
            request.Triage(Guid.NewGuid());
            request.Accept();
            request.MarkWaitingForCustomer();
        },
        [ServiceRequestStatus.InProgress] = request =>
        {
            request.Triage(Guid.NewGuid());
            request.Accept();
            request.MarkWorkStarted();
        },
        [ServiceRequestStatus.WaitingParts] = request =>
        {
            request.Triage(Guid.NewGuid());
            request.Accept();
            request.MarkWorkStarted();
            request.MarkWaitingForParts();
        },
        [ServiceRequestStatus.Resolved] = request =>
        {
            request.Triage(Guid.NewGuid());
            request.Accept();
            request.MarkWorkStarted();
            request.Resolve();
        },
        [ServiceRequestStatus.Closed] = request =>
        {
            request.Triage(Guid.NewGuid());
            request.Accept();
            request.MarkWorkStarted();
            request.Resolve();
            request.Close("matrix");
        }
    };

    private static readonly Dictionary<WorkOrderStatus, Action<WorkOrder, bool>> OrderTransitions = new()
    {
        [WorkOrderStatus.Draft] = (_, _) => { },
        [WorkOrderStatus.Diagnosis] = (order, _) => order.StartDiagnosis(),
        [WorkOrderStatus.AwaitingApproval] = (order, _) =>
        {
            order.StartDiagnosis();
            order.CompleteDiagnosis("fault", 0m, 0m);
        },
        [WorkOrderStatus.Approved] = (order, _) =>
        {
            order.StartDiagnosis();
            order.CompleteDiagnosis("fault", 0m, 0m);
            order.ApproveEstimate();
        },
        [WorkOrderStatus.Scheduled] = (order, _) =>
        {
            order.StartDiagnosis();
            order.CompleteDiagnosis("fault", 0m, 0m);
            order.ApproveEstimate();
            order.Schedule(Guid.NewGuid(), "Tech", DateTimeOffset.UtcNow.AddHours(1));
        },
        [WorkOrderStatus.WaitingParts] = (order, started) =>
        {
            order.StartDiagnosis();
            order.CompleteDiagnosis("fault", 0m, 0m);
            order.ApproveEstimate();
            order.Schedule(Guid.NewGuid(), "Tech", DateTimeOffset.UtcNow.AddHours(1));
            if (started)
            {
                order.Start();
            }

            order.WaitForParts();
        },
        [WorkOrderStatus.InProgress] = (order, _) =>
        {
            order.StartDiagnosis();
            order.CompleteDiagnosis("fault", 0m, 0m);
            order.ApproveEstimate();
            order.Schedule(Guid.NewGuid(), "Tech", DateTimeOffset.UtcNow.AddHours(1));
            order.Start();
        },
        [WorkOrderStatus.QualityCheck] = (order, _) =>
        {
            order.StartDiagnosis();
            order.CompleteDiagnosis("fault", 0m, 0m);
            order.ApproveEstimate();
            order.Schedule(Guid.NewGuid(), "Tech", DateTimeOffset.UtcNow.AddHours(1));
            order.Start();
            order.Complete("done", 30);
        },
        [WorkOrderStatus.Rework] = (order, _) =>
        {
            order.StartDiagnosis();
            order.CompleteDiagnosis("fault", 0m, 0m);
            order.ApproveEstimate();
            order.Schedule(Guid.NewGuid(), "Tech", DateTimeOffset.UtcNow.AddHours(1));
            order.Start();
            order.Complete("done", 30);
            order.FailQualityCheck("Quality rework");
        },
        [WorkOrderStatus.Completed] = (order, _) =>
        {
            order.StartDiagnosis();
            order.CompleteDiagnosis("fault", 0m, 0m);
            order.ApproveEstimate();
            order.Schedule(Guid.NewGuid(), "Tech", DateTimeOffset.UtcNow.AddHours(1));
            order.Start();
            order.Complete("done", 30);
            order.PassQualityCheck();
        },
        [WorkOrderStatus.Delivered] = (order, _) =>
        {
            order.StartDiagnosis();
            order.CompleteDiagnosis("fault", 0m, 0m);
            order.ApproveEstimate();
            order.Schedule(Guid.NewGuid(), "Tech", DateTimeOffset.UtcNow.AddHours(1));
            order.Start();
            order.Complete("done", 30);
            order.PassQualityCheck();
            order.Deliver();
        },
        [WorkOrderStatus.Rejected] = (order, _) =>
        {
            order.StartDiagnosis();
            order.CompleteDiagnosis("fault", 0m, 0m);
            order.RejectEstimate();
        },
        [WorkOrderStatus.Cancelled] = (order, _) =>
        {
            order.StartDiagnosis();
            order.Cancel("SERVICE_CENTER", "OTHER", "no", Guid.NewGuid(), DateTimeOffset.UtcNow);
        }
    };
}
