const rupees = new Intl.NumberFormat("en-IN");

export function formatRupees(amount: number) {
  return `₹${rupees.format(amount)}`;
}
