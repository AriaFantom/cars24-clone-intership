export type DemoCar = {
  id: number
  year: number
  brand: string
  model: string
  variant: string
  price: number
  distance: string
  fuel: string
  transmission: string
  location: string
  category: "Cars24 owned" | "Direct seller"
}

export const demoCars: DemoCar[] = [
  { id: 1, year: 2024, brand: "Renault", model: "Kwid", variant: "Climber MT 1.0", price: 464000, distance: "19,171 km", fuel: "Petrol", transmission: "Manual", location: "Sholinganallur, Chennai", category: "Cars24 owned" },
  { id: 2, year: 2016, brand: "Hyundai", model: "i20 Active", variant: "1.2 S", price: 332000, distance: "51,534 km", fuel: "Petrol", transmission: "Manual", location: "Rohini, New Delhi", category: "Cars24 owned" },
  { id: 3, year: 2021, brand: "Tata", model: "Nexon", variant: "XZ Plus", price: 785000, distance: "28,620 km", fuel: "Petrol", transmission: "Manual", location: "Whitefield, Bengaluru", category: "Direct seller" },
  { id: 4, year: 2020, brand: "Maruti Suzuki", model: "Baleno", variant: "Zeta", price: 598000, distance: "35,780 km", fuel: "Petrol", transmission: "Manual", location: "Salt Lake, Kolkata", category: "Cars24 owned" },
  { id: 5, year: 2022, brand: "Mahindra", model: "Thar", variant: "LX 4WD", price: 1290000, distance: "22,405 km", fuel: "Diesel", transmission: "Automatic", location: "Andheri, Mumbai", category: "Direct seller" },
  { id: 6, year: 2019, brand: "Honda", model: "City", variant: "VX CVT", price: 725000, distance: "43,210 km", fuel: "Petrol", transmission: "Automatic", location: "Cyber City, Gurugram", category: "Cars24 owned" },
]

export function formatRupees(amount: number) {
  return `₹${new Intl.NumberFormat("en-IN").format(amount)}`
}
