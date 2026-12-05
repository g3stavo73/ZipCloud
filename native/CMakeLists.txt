cmake_minimum_required(VERSION 3.16)
project(zipcloud_native CXX)

set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)

add_library(zipcloud_native src/zipcloud_native.cpp)
target_include_directories(zipcloud_native PUBLIC include)
