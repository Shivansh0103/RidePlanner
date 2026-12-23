import AnalyticsIcon from "@mui/icons-material/Analytics";
import FormatListBulletedIcon from "@mui/icons-material/FormatListBulleted";
import ReceiptLongIcon from "@mui/icons-material/ReceiptLong";
import { Box, Paper, Tab, Tabs } from "@mui/material";
import { useQueryClient } from "@tanstack/react-query";
import { useEffect, useRef, useState } from "react";

import { useProfile } from "@/features/profile";
import { summaryKeys } from "@/features/summary/api/summaryKeys";
import ErrorState from "@/shared/ui/ErrorState";

import { calculateFuelEstimate } from "../api/budgetApi";
import { budgetKeys } from "../api/budgetKeys";
import { useCalculateFuelEstimate } from "../hooks/useCalculateFuelEstimate";
import { useCreateBudgetEstimate } from "../hooks/useCreateBudgetEstimate";
import { useCreateExpense } from "../hooks/useCreateExpense";
import { useDeleteBudgetEstimate } from "../hooks/useDeleteBudgetEstimate";
import { useDeleteExpense } from "../hooks/useDeleteExpense";
import { useTripBudget } from "../hooks/useTripBudget";
import { useUpdateBudgetEstimate } from "../hooks/useUpdateBudgetEstimate";
import { useUpdateExpense } from "../hooks/useUpdateExpense";
import { useUpdateTripBudget } from "../hooks/useUpdateTripBudget";
import type { CreateEstimateRequest } from "../schemas/createEstimateSchema";
import type { ExpenseFormValues } from "../schemas/expenseSchemas";
import type { FuelCalculatorRequest } from "../schemas/fuelCalculatorSchema";
import type { UpdateBudgetRequest } from "../schemas/updateBudgetSchema";
import type { UpdateEstimateRequest } from "../schemas/updateEstimateSchema";
import type { BudgetCategoryType, BudgetEstimate, Expense } from "../types/budget";
import BudgetSkeleton from "./BudgetSkeleton";
import BudgetSummaryCards from "./BudgetSummaryCards";
import BudgetVsActualBreakdown from "./BudgetVsActualBreakdown";
import CategoryBreakdown from "./CategoryBreakdown";
import CreateEstimateDialog from "./CreateEstimateDialog";
import DeleteEstimateDialog from "./DeleteEstimateDialog";
import DeleteExpenseDialog from "./DeleteExpenseDialog";
import EditBudgetDialog from "./EditBudgetDialog";
import EditEstimateDialog from "./EditEstimateDialog";
import ExpenseLogTable from "./ExpenseLogTable";
import FuelCalculatorDialog from "./FuelCalculatorDialog";
import LogExpenseDialog from "./LogExpenseDialog";

interface BudgetSectionProps {
  tripId: string;
  routeDistanceKm?: number;
  tripStatus?: string;
}

type BudgetSubTab = "analysis" | "estimates" | "expenses";

export default function BudgetSection({
  tripId,
  routeDistanceKm = 0,
  tripStatus = "Planning",
}: BudgetSectionProps) {
  const { data: budget, isLoading, isError } = useTripBudget(tripId);
  const { data: profile } = useProfile();
  const defaultMileage = profile?.defaultFuelEfficiencyKmPerLitre ?? 15;

  // Sub-tab view state: auto-select according to expedition lifecycle stage
  const defaultSubTab: BudgetSubTab =
    tripStatus === "Active"
      ? "expenses"
      : tripStatus === "Completed"
      ? "analysis"
      : "estimates";

  const [activeTab, setActiveTab] = useState<BudgetSubTab>(defaultSubTab);

  // Budget mutations
  const updateBudgetMutation = useUpdateTripBudget(tripId);
  const createEstimateMutation = useCreateBudgetEstimate(tripId);
  const updateEstimateMutation = useUpdateBudgetEstimate(tripId);
  const deleteEstimateMutation = useDeleteBudgetEstimate(tripId);
  const calculateFuelMutation = useCalculateFuelEstimate(tripId);

  // Expense mutations
  const createExpenseMutation = useCreateExpense(tripId);
  const updateExpenseMutation = useUpdateExpense(tripId);
  const deleteExpenseMutation = useDeleteExpense(tripId);

  const queryClient = useQueryClient();

  // Auto-sync fuel estimate whenever route distance changes
  const lastSyncedDistanceRef = useRef<number>(0);

  useEffect(() => {
    if (
      routeDistanceKm > 0 &&
      Math.abs(routeDistanceKm - lastSyncedDistanceRef.current) >= 0.1 &&
      budget
    ) {
      const fuelCategory = budget.categories?.find((c) => c.category === "Fuel");
      const hasOnlyAutoFuel =
        !fuelCategory ||
        fuelCategory.estimates.length === 0 ||
        fuelCategory.estimates.every((e) =>
          e.title.toLowerCase().includes("fuel") ||
          e.title.toLowerCase().includes("route") ||
          e.title.toLowerCase().includes("petrol") ||
          e.title.toLowerCase().includes("diesel")
        );

      if (hasOnlyAutoFuel) {
        lastSyncedDistanceRef.current = routeDistanceKm;
        calculateFuelEstimate(tripId, {
          routeDistanceKm,
          vehicleMileage: defaultMileage,
          fuelPricePerLiter: 100,
        })
          .then(() => {
            queryClient.invalidateQueries({ queryKey: budgetKeys.detail(tripId) });
            queryClient.invalidateQueries({ queryKey: summaryKeys.tripSummary(tripId) });
          })
          .catch((err) => {
            console.warn("Silent background fuel sync failed:", err);
          });
      }
    }
  }, [routeDistanceKm, tripId, budget, defaultMileage, queryClient]);

  // Budget Dialog states
  const [isEditBudgetOpen, setIsEditBudgetOpen] = useState(false);

  const [isCreateEstimateOpen, setIsCreateEstimateOpen] = useState(false);
  const [createEstimateCategory, setCreateEstimateCategory] =
    useState<BudgetCategoryType>("Fuel");

  const [isEditEstimateOpen, setIsEditEstimateOpen] = useState(false);
  const [editingEstimate, setEditingEstimate] =
    useState<BudgetEstimate | null>(null);

  const [isDeleteEstimateOpen, setIsDeleteEstimateOpen] = useState(false);
  const [deletingEstimate, setDeletingEstimate] =
    useState<BudgetEstimate | null>(null);

  const [isFuelCalculatorOpen, setIsFuelCalculatorOpen] = useState(false);

  // Expense Dialog states
  const [isLogExpenseOpen, setIsLogExpenseOpen] = useState(false);
  const [logExpenseCategory, setLogExpenseCategory] =
    useState<BudgetCategoryType>("Fuel");

  const [editingExpense, setEditingExpense] = useState<Expense | null>(null);

  const [isDeleteExpenseOpen, setIsDeleteExpenseOpen] = useState(false);
  const [deletingExpense, setDeletingExpense] = useState<Expense | null>(null);

  if (isLoading) {
    return <BudgetSkeleton />;
  }

  if (isError || !budget) {
    return <ErrorState message="Unable to load trip budget." />;
  }

  // Extract all expenses across categories
  const allExpenses: Expense[] = budget.categories
    ? budget.categories.flatMap((cat) => cat.expenses || [])
    : [];

  // Handlers for Estimates
  const handleOpenAddEstimate = (categoryType: BudgetCategoryType) => {
    setCreateEstimateCategory(categoryType);
    setIsCreateEstimateOpen(true);
  };

  const handleOpenEditEstimate = (estimate: BudgetEstimate) => {
    setEditingEstimate(estimate);
    setIsEditEstimateOpen(true);
  };

  const handleOpenDeleteEstimate = (estimate: BudgetEstimate) => {
    setDeletingEstimate(estimate);
    setIsDeleteEstimateOpen(true);
  };

  // Handlers for Expenses
  const handleOpenAddExpense = (categoryType: BudgetCategoryType = "Fuel") => {
    setLogExpenseCategory(categoryType);
    setEditingExpense(null);
    setIsLogExpenseOpen(true);
  };

  const handleOpenEditExpense = (expense: Expense) => {
    setEditingExpense(expense);
    setIsLogExpenseOpen(true);
  };

  const handleOpenDeleteExpense = (expense: Expense) => {
    setDeletingExpense(expense);
    setIsDeleteExpenseOpen(true);
  };

  // Form Submissions
  const handleUpdateBudget = async (data: UpdateBudgetRequest) => {
    await updateBudgetMutation.mutateAsync(data);
  };

  const handleCreateEstimate = async (data: CreateEstimateRequest) => {
    await createEstimateMutation.mutateAsync(data);
  };

  const handleUpdateEstimate = async (
    estimateId: string,
    data: UpdateEstimateRequest
  ) => {
    await updateEstimateMutation.mutateAsync({ estimateId, request: data });
  };

  const handleDeleteEstimate = async (estimateId: string) => {
    await deleteEstimateMutation.mutateAsync(estimateId);
  };

  const handleCalculateFuel = async (data: FuelCalculatorRequest) => {
    await calculateFuelMutation.mutateAsync(data);
  };

  const handleSaveExpense = async (data: ExpenseFormValues) => {
    if (editingExpense) {
      await updateExpenseMutation.mutateAsync({
        expenseId: editingExpense.id,
        request: data,
      });
    } else {
      await createExpenseMutation.mutateAsync(data);
    }
  };

  const handleDeleteExpense = async (expenseId: string) => {
    await deleteExpenseMutation.mutateAsync(expenseId);
  };

  const hasFuelEstimate = budget.categories.some(
    (c) => c.category === "Fuel" && c.estimates.length > 0
  );

  return (
    <Box sx={{ mt: 2 }}>
      {/* Summary Cards */}
      <BudgetSummaryCards
        targetBudget={budget.targetBudget}
        estimatedCost={budget.estimatedCost}
        actualCost={budget.actualCost}
        remainingTargetBuffer={budget.remainingTargetBuffer}
        onEditBudget={() => setIsEditBudgetOpen(true)}
        onCalculateFuel={() => setIsFuelCalculatorOpen(true)}
        hasFuelEstimate={hasFuelEstimate}
      />

      {/* View Switcher Sub-tabs */}
      <Paper
        className="glass-panel neo-convex"
        sx={{
          borderRadius: 2,
          mt: 3,
          p: 0.5,
          bgcolor: (theme) => (theme.palette.mode === "dark" ? "#141313" : "#f1f5f9"),
          border: "1px solid",
          borderColor: "divider",
        }}
      >
        <Tabs
          value={activeTab}
          onChange={(_, newValue) => setActiveTab(newValue)}
          variant="fullWidth"
          sx={{
            minHeight: 40,
            "& .MuiTabs-indicator": {
              bgcolor: "primary.main",
              height: "100%",
              borderRadius: 1.5,
              zIndex: 0,
            },
            "& .MuiTab-root": {
              minHeight: 40,
              py: 0.8,
              fontSize: "0.74rem",
              fontFamily: '"JetBrains Mono", monospace',
              fontWeight: 700,
              color: "text.secondary",
              zIndex: 1,
              textTransform: "none",
              "&.Mui-selected": {
                color: "#ffffff",
              },
            },
          }}
        >
          <Tab
            icon={<AnalyticsIcon sx={{ fontSize: 16 }} />}
            iconPosition="start"
            label="Budget vs Actual Analysis"
            value="analysis"
          />
          <Tab
            icon={<FormatListBulletedIcon sx={{ fontSize: 16 }} />}
            iconPosition="start"
            label="Planned Estimates"
            value="estimates"
          />
          <Tab
            icon={<ReceiptLongIcon sx={{ fontSize: 16 }} />}
            iconPosition="start"
            label={`Expense Log (${allExpenses.length})`}
            value="expenses"
          />
        </Tabs>
      </Paper>

      {/* Tab 1: Budget vs Actual Analysis */}
      {activeTab === "analysis" && (
        <BudgetVsActualBreakdown categories={budget.categories} />
      )}

      {/* Tab 2: Planned Estimates */}
      {activeTab === "estimates" && (
        <CategoryBreakdown
          categories={budget.categories}
          onAddEstimate={handleOpenAddEstimate}
          onEditEstimate={handleOpenEditEstimate}
          onDeleteEstimate={handleOpenDeleteEstimate}
          routeDistanceKm={routeDistanceKm}
          onCalculateFuel={() => setIsFuelCalculatorOpen(true)}
          defaultMileage={defaultMileage}
        />
      )}

      {/* Tab 3: Actual Expense Log */}
      {activeTab === "expenses" && (
        <ExpenseLogTable
          expenses={allExpenses}
          onAddExpense={() => handleOpenAddExpense("Fuel")}
          onEditExpense={handleOpenEditExpense}
          onDeleteExpense={handleOpenDeleteExpense}
        />
      )}

      {/* Modals owned by BudgetSection */}
      <EditBudgetDialog
        open={isEditBudgetOpen}
        initialTargetBudget={budget.targetBudget}
        onClose={() => setIsEditBudgetOpen(false)}
        onSubmit={handleUpdateBudget}
        isLoading={updateBudgetMutation.isPending}
      />

      <CreateEstimateDialog
        open={isCreateEstimateOpen}
        defaultCategory={createEstimateCategory}
        onClose={() => setIsCreateEstimateOpen(false)}
        onSubmit={handleCreateEstimate}
        isLoading={createEstimateMutation.isPending}
      />

      <EditEstimateDialog
        open={isEditEstimateOpen}
        estimate={editingEstimate}
        onClose={() => {
          setIsEditEstimateOpen(false);
          setEditingEstimate(null);
        }}
        onSubmit={handleUpdateEstimate}
        isLoading={updateEstimateMutation.isPending}
      />

      <DeleteEstimateDialog
        open={isDeleteEstimateOpen}
        estimate={deletingEstimate}
        onClose={() => {
          setIsDeleteEstimateOpen(false);
          setDeletingEstimate(null);
        }}
        onConfirm={handleDeleteEstimate}
        isLoading={deleteEstimateMutation.isPending}
      />

      <FuelCalculatorDialog
        open={isFuelCalculatorOpen}
        routeDistanceKm={routeDistanceKm}
        onClose={() => setIsFuelCalculatorOpen(false)}
        onSubmit={handleCalculateFuel}
        isLoading={calculateFuelMutation.isPending}
        defaultMileage={defaultMileage}
      />

      {/* Expense Modals */}
      <LogExpenseDialog
        open={isLogExpenseOpen}
        expense={editingExpense}
        defaultCategory={logExpenseCategory}
        onClose={() => {
          setIsLogExpenseOpen(false);
          setEditingExpense(null);
        }}
        onSubmit={handleSaveExpense}
        isLoading={
          createExpenseMutation.isPending || updateExpenseMutation.isPending
        }
      />

      <DeleteExpenseDialog
        open={isDeleteExpenseOpen}
        expense={deletingExpense}
        onClose={() => {
          setIsDeleteExpenseOpen(false);
          setDeletingExpense(null);
        }}
        onConfirm={handleDeleteExpense}
        isLoading={deleteExpenseMutation.isPending}
      />
    </Box>
  );
}
